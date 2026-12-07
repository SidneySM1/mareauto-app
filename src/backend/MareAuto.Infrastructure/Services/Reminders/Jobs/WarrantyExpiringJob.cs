using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Warranties;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Reminders.Jobs;

/// <summary>
/// <c>warranty.expiring</c> (NOTIFICACOES §3 e §7): a garantia vigente vence em ≤ 15 dias e vale
/// oferecer uma checagem antes. O EVENTO é deste módulo; a CONTA de "quais vencem" é do módulo
/// <c>garantia</c> — <see cref="IWarrantyService.AVencerAsync"/>, que já devolve só as
/// <c>Active</c> com <c>EndsAt</c> entre hoje e hoje+dias e <c>ExpiringNotifiedAt</c> nulo. Nada
/// disso é refeito aqui.
///
/// <b>Por que o serviço vem do <see cref="IServiceProvider"/> e não do construtor:</b> o módulo
/// <c>garantia</c> é registrado por <c>AddGarantia()</c> e pode não estar numa instalação. Com
/// <c>GetService</c> o job continua compilando e simplesmente não faz nada; com injeção obrigatória,
/// o <c>SchedulerWorker</c> estouraria ao resolver o escopo do tick.
///
/// <b>A marca vem ANTES do commit.</b> <see cref="IWarrantyService.MarcarAvisoDeVencimentoAsync"/>
/// grava <c>ExpiringNotifiedAt</c> no mesmo <c>AppDbContext</c>, dentro da transação do
/// <c>CommitAsync</c>. Marcar depois abriria uma janela em que o processo cai entre o envio e a
/// marca — e o cliente receberia o mesmo aviso no dia seguinte.
/// </summary>
public sealed class WarrantyExpiringJob : IScheduledJob
{
    /// <summary>Teto por execução (a janela é de 15 dias; mais que isso é importação de dados).</summary>
    public const int MaximoPorExecucao = 50;

    private readonly AppDbContext _db;
    private readonly IReminderService _lembretes;
    private readonly IUnitOfWork _uow;
    private readonly IServiceProvider _sp;
    private readonly ILogger<WarrantyExpiringJob> _log;
    private readonly TimeProvider _relogio;

    public WarrantyExpiringJob(AppDbContext db, IReminderService lembretes, IUnitOfWork uow,
        IServiceProvider sp, ILogger<WarrantyExpiringJob> log, TimeProvider? relogio = null)
    {
        _db = db;
        _lembretes = lembretes;
        _uow = uow;
        _sp = sp;
        _log = log;
        _relogio = relogio ?? TimeProvider.System;
    }

    public string Key => "reminders.warranty_expiring";

    /// <summary>Uma vez por hora: a janela do aviso é de 15 dias, não de minutos.</summary>
    public TimeSpan Interval => TimeSpan.FromHours(1);

    public async Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct)
    {
        var garantias = _sp.GetService<IWarrantyService>();
        if (garantias is null) return;

        var agoraUtc = _relogio.GetUtcNow().UtcDateTime;

        // Lote diário na janela da manhã: o aviso é marketing e não precisa sair à meia-noite.
        if (!HorariosDeLembrete.NaJanelaDoLote(localNow, HorariosDeLembrete.HorarioDoLote)) return;

        var inicioDoDia = HorariosDeLembrete.InicioDoDiaUtc(localNow, agoraUtc);
        if (await _lembretes.LoteDoDiaJaRodouAsync(tenantId, ReminderType.WarrantyExpiring, inicioDoDia, ct)) return;

        var aVencer = await garantias.AVencerAsync(tenantId, WarrantyService.JanelaDeAvisoEmDias, ct);
        if (aVencer.Count == 0) return;

        // Marketing exige opt-in (NOTIFICACOES §3 marca warranty.expiring como "sim").
        var clienteIds = aVencer.Select(g => g.Garantia.CustomerId).Distinct().ToList();
        var podeFalar = (await _db.Customers.AsNoTracking()
            .Where(c => c.TenantId == tenantId && clienteIds.Contains(c.Id)
                        && c.IsActive && c.PhoneIsWhatsApp && c.WhatsAppMarketingAllowed)
            .Select(c => c.Id)
            .ToListAsync(ct)).ToHashSet();
        if (podeFalar.Count == 0) return;

        var hoje = HorariosDeLembrete.DiaLocal(localNow);
        var criados = new List<Guid>();
        var avisadas = new List<Guid>();

        foreach (var item in aVencer.Take(MaximoPorExecucao))
        {
            ct.ThrowIfCancellationRequested();

            var garantia = item.Garantia;
            if (!podeFalar.Contains(garantia.CustomerId)) continue;

            var lembrete = await _lembretes.GarantirAsync(new NovoLembrete(
                TenantId: tenantId,
                Tipo: ReminderType.WarrantyExpiring,
                CustomerId: garantia.CustomerId,
                DueAtUtc: HorariosDeLembrete.ParaUtc(hoje, HorariosDeLembrete.HorarioDoLote, localNow, agoraUtc),
                DedupeKey: ChavesDeLembrete.Garantia(garantia.Id),
                Canal: ReminderChannel.Both,
                Mensagem: TextosDeLembrete.MotivoDaGarantia(garantia.Description, item.DiasParaVencer),
                // O record do evento é do módulo garantia; aqui só se publica (NOTIFICACOES §7).
                Evento: new Domain.Events.WarrantyExpiringEvent(garantia, item.Veiculo),
                VehicleId: garantia.VehicleId,
                ServiceOrderId: garantia.ServiceOrderId,
                ServiceWarrantyId: garantia.Id), ct);

            if (lembrete is null) continue;

            criados.Add(lembrete.Id);
            avisadas.Add(garantia.Id);
        }

        if (criados.Count == 0) return;

        // ANTES do commit, na mesma transação: sem isto o aviso repete amanhã.
        await garantias.MarcarAvisoDeVencimentoAsync(tenantId, avisadas, ct);

        await _uow.CommitAsync(ct);

        await _lembretes.VincularMensagensAsync(tenantId, criados, ct);
        await _db.SaveChangesAsync(ct);

        _log.LogInformation("Garantia vencendo: {Qtd} aviso(s) gerado(s) no tenant {TenantId}.", criados.Count, tenantId);
    }
}
