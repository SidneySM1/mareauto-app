using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.ServiceOrders;
using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Reminders.Jobs;

/// <summary>
/// <c>post_delivery.follow_up</c> (LEM-01; OS-11; NOTIFICACOES §3): "tudo certo com o carro depois do
/// serviço?", <c>FollowUpDelayDays</c> (3) dias após a entrega. Executado pelo <c>SchedulerWorker</c>
/// da fundação.
///
/// Diferente da preventiva, este NÃO é lote de horário fixo: é TRANSACIONAL (a última etapa do
/// atendimento), não conta no teto semanal de marketing e sai no primeiro horário permitido pela
/// janela do cliente — quem decide a hora é o despachante (<c>ScheduledFor</c>), não este job.
///
/// A janela olha mais para trás do que o atraso configurado
/// (<see cref="JanelaDeRecuperacao"/>): se o processo ficou fora do ar dois dias, as entregas daquele
/// período ainda recebem o acompanhamento em vez de ficarem sem nada. O que já tem lembrete é
/// descartado pela chave <c>post_delivery|{osId}|-</c> (1× por OS, para sempre).
/// </summary>
public sealed class PostDeliveryFollowUpJob : IScheduledJob
{
    /// <summary>Quanto para trás recuperar entregas que ficaram sem acompanhamento.</summary>
    public static readonly TimeSpan JanelaDeRecuperacao = TimeSpan.FromDays(7);

    /// <summary>Teto por execução: evita que um banco recém-importado dispare centenas de mensagens.</summary>
    public const int MaximoPorExecucao = 50;

    private readonly AppDbContext _db;
    private readonly IReminderService _lembretes;
    private readonly IUnitOfWork _uow;
    private readonly ILogger<PostDeliveryFollowUpJob> _log;
    private readonly TimeProvider _relogio;

    /// <summary>
    /// O link público da OS, que vira o BOTÃO do template na Meta. Opcional porque <c>OsLinks</c> é
    /// registrado pelo módulo <c>os</c>; sem ele o aviso continua saindo, mas sem botão.
    /// </summary>
    private readonly OsLinks? _links;

    public PostDeliveryFollowUpJob(AppDbContext db, IReminderService lembretes, IUnitOfWork uow,
        ILogger<PostDeliveryFollowUpJob> log, TimeProvider? relogio = null, OsLinks? links = null)
    {
        _db = db;
        _lembretes = lembretes;
        _uow = uow;
        _log = log;
        _relogio = relogio ?? TimeProvider.System;
        _links = links;
    }

    /// <summary>Link público da OS; <c>null</c> sem o módulo <c>os</c> ou sem chave de assinatura.</summary>
    private string? LinkDaOs(ServiceOrder os)
    {
        if (_links is null) return null;
        try { return _links.Acompanhamento(os); }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Não deu para montar o link público da OS {OsId} no pós-entrega.", os.Id);
            return null;
        }
    }

    public string Key => "reminders.post_delivery";

    /// <summary>15 min: o atraso é medido em dias e a hora do envio é da janela do cliente.</summary>
    public TimeSpan Interval => TimeSpan.FromMinutes(15);

    public async Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct)
    {
        var agoraUtc = _relogio.GetUtcNow().UtcDateTime;

        var dias = await _db.TenantSettings.AsNoTracking()
            .Where(s => s.TenantId == tenantId)
            .Select(s => (int?)s.FollowUpDelayDays)
            .FirstOrDefaultAsync(ct);

        // 0 ou negativo desliga o acompanhamento (a oficina que não quer "tudo certo?" só zera o campo).
        if (dias is null or <= 0) return;

        var ate = agoraUtc.AddDays(-dias.Value);
        var de = ate - JanelaDeRecuperacao;

        var entregues = await _db.ServiceOrders.AsNoTracking()
            .Where(o => o.TenantId == tenantId
                        && o.Status == ServiceOrderStatus.Delivered
                        && o.DeliveredAt != null && o.DeliveredAt >= de && o.DeliveredAt <= ate)
            .OrderBy(o => o.DeliveredAt)
            .Take(MaximoPorExecucao * 2)
            .ToListAsync(ct);
        if (entregues.Count == 0) return;

        // Uma consulta para o lote: as OS que já têm acompanhamento.
        var osIds = entregues.Select(o => o.Id).ToList();
        var jaTem = await _db.Reminders.IgnoreQueryFilters()
            .Where(r => r.TenantId == tenantId && r.Type == ReminderType.PostDeliveryFollowUp
                        && r.ServiceOrderId != null && osIds.Contains(r.ServiceOrderId.Value))
            .Select(r => r.ServiceOrderId!.Value)
            .ToListAsync(ct);
        var pendentes = entregues.Where(o => !jaTem.Contains(o.Id)).Take(MaximoPorExecucao).ToList();
        if (pendentes.Count == 0) return;

        // Transacional: exige o consentimento do próprio atendimento, não o de marketing.
        var clienteIds = pendentes.Select(o => o.CustomerId).Distinct().ToList();
        var podeFalar = (await _db.Customers.AsNoTracking()
            .Where(c => c.TenantId == tenantId && clienteIds.Contains(c.Id)
                        && c.PhoneIsWhatsApp && c.WhatsAppTransactionalAllowed)
            .Select(c => c.Id)
            .ToListAsync(ct)).ToHashSet();

        var veiculoIds = pendentes.Select(o => o.VehicleId).Distinct().ToList();
        var veiculos = await _db.Vehicles.AsNoTracking()
            .Where(v => v.TenantId == tenantId && veiculoIds.Contains(v.Id))
            .ToDictionaryAsync(v => v.Id, ct);

        var criados = new List<Guid>();
        foreach (var os in pendentes)
        {
            ct.ThrowIfCancellationRequested();
            if (!podeFalar.Contains(os.CustomerId)) continue;

            veiculos.TryGetValue(os.VehicleId, out var veiculo);

            var lembrete = await _lembretes.GarantirAsync(new NovoLembrete(
                TenantId: tenantId,
                Tipo: ReminderType.PostDeliveryFollowUp,
                CustomerId: os.CustomerId,
                // Vence agora: o atraso de FollowUpDelayDays já passou; a hora é da janela de envio.
                DueAtUtc: agoraUtc,
                DedupeKey: ChavesDeLembrete.PosEntrega(os.Id),
                Canal: ReminderChannel.WhatsApp,
                Mensagem: TextosDeLembrete.MotivoDoPosEntrega(os.Number, TextosDeLembrete.Veiculo(veiculo)),
                Evento: ConstrutorDeEventosDeLembrete.PosEntrega(os, veiculo, LinkDaOs(os)),
                VehicleId: os.VehicleId,
                ServiceOrderId: os.Id), ct);

            if (lembrete is not null) criados.Add(lembrete.Id);
        }

        if (criados.Count == 0) return;

        await _uow.CommitAsync(ct);

        await _lembretes.VincularMensagensAsync(tenantId, criados, ct);
        await _db.SaveChangesAsync(ct);

        _log.LogInformation("Pós-entrega: {Qtd} acompanhamento(s) gerado(s) no tenant {TenantId}.", criados.Count, tenantId);
    }
}
