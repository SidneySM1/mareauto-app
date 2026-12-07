using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Reminders.Jobs;

/// <summary>
/// <c>customer.birthday</c> (NOTIFICACOES §3: "10:00 do aniversário, DESLIGADO por padrão"; LEM-01).
///
/// Três guardas, nesta ordem, e todas importam:
/// <list type="number">
///   <item><b>a regra do tenant.</b> O catálogo semeia <c>customer.birthday</c> com
///   <c>Enabled=false</c>; a oficina liga em Mensagens › Regras quando quiser. O despachante já
///   respeitaria isso, mas o job confere ANTES — senão a fila da recepção enche todo dia de
///   lembretes que nunca viram mensagem;</item>
///   <item><b>opt-in de marketing</b> (NOTIFICACOES §0 item 2): felicitação é marketing, conta no
///   teto semanal e leva link de opt-out;</item>
///   <item><b>1× por ano por cliente</b> — a chave <c>Birthday|{clienteId}|{ano}</c>.</item>
/// </list>
///
/// O mês e o dia são comparados EM MEMÓRIA, de propósito: <c>DateOnly.Month</c> em consulta depende
/// do provedor, e esta varredura roda uma vez por dia, só dentro da janela das 10:00, sobre os
/// clientes que já têm data de nascimento e opt-in.
/// </summary>
public sealed class BirthdayJob : IScheduledJob
{
    /// <summary>Teto de clientes lidos na varredura do dia.</summary>
    private const int TetoDeVarredura = 20_000;

    /// <summary>Teto de felicitações por dia (uma oficina real não tem 50 aniversariantes no dia).</summary>
    public const int MaximoPorDia = 50;

    private readonly AppDbContext _db;
    private readonly IReminderService _lembretes;
    private readonly ConstrutorDeEventosDeLembrete _eventos;
    private readonly IUnitOfWork _uow;
    private readonly ILogger<BirthdayJob> _log;
    private readonly TimeProvider _relogio;

    public BirthdayJob(AppDbContext db, IReminderService lembretes, ConstrutorDeEventosDeLembrete eventos,
        IUnitOfWork uow, ILogger<BirthdayJob> log, TimeProvider? relogio = null)
    {
        _db = db;
        _lembretes = lembretes;
        _eventos = eventos;
        _uow = uow;
        _log = log;
        _relogio = relogio ?? TimeProvider.System;
    }

    public string Key => "reminders.birthday";

    /// <summary>10 min: pega a janela de 1 h das 10:00 em qualquer fuso.</summary>
    public TimeSpan Interval => TimeSpan.FromMinutes(10);

    public async Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct)
    {
        var agoraUtc = _relogio.GetUtcNow().UtcDateTime;
        if (!HorariosDeLembrete.NaJanelaDoLote(localNow, HorariosDeLembrete.HorarioDoAniversario)) return;

        // A regra do catálogo manda. Regra ausente = módulo `mensagens` sem seed: nada sairia mesmo.
        var ligado = await _db.NotificationRules.AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.EventKey == Domain.Events.LembretesEventKeys.CustomerBirthday)
            .Select(r => (bool?)r.Enabled)
            .FirstOrDefaultAsync(ct);
        if (ligado is not true) return;

        var inicioDoDia = HorariosDeLembrete.InicioDoDiaUtc(localNow, agoraUtc);
        if (await _lembretes.LoteDoDiaJaRodouAsync(tenantId, ReminderType.Birthday, inicioDoDia, ct)) return;

        var hoje = HorariosDeLembrete.DiaLocal(localNow);

        var candidatos = await _db.Customers.AsNoTracking()
            .Where(c => c.TenantId == tenantId
                        && c.BirthDate != null
                        && c.IsActive && c.PhoneIsWhatsApp && c.WhatsAppMarketingAllowed)
            .Take(TetoDeVarredura)
            .ToListAsync(ct);
        if (candidatos.Count == 0) return;

        var aniversariantes = candidatos.Where(c => EhHoje(c.BirthDate!.Value, hoje)).Take(MaximoPorDia).ToList();
        if (aniversariantes.Count == 0) return;

        var tenant = await _db.Tenants.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => new { t.Name, t.TradeName })
            .FirstOrDefaultAsync(ct);
        // Fantasia quando houver — é o nome que o cliente reconhece (Tenant.NomeExibicao).
        var oficina = string.IsNullOrWhiteSpace(tenant?.TradeName) ? tenant?.Name : tenant.TradeName;
        if (string.IsNullOrWhiteSpace(oficina)) oficina = "a oficina";

        var criados = new List<Guid>();
        foreach (var cliente in aniversariantes)
        {
            ct.ThrowIfCancellationRequested();

            var lembrete = await _lembretes.GarantirAsync(new NovoLembrete(
                TenantId: tenantId,
                Tipo: ReminderType.Birthday,
                CustomerId: cliente.Id,
                DueAtUtc: HorariosDeLembrete.ParaUtc(hoje, HorariosDeLembrete.HorarioDoAniversario, localNow, agoraUtc),
                DedupeKey: ChavesDeLembrete.Aniversario(cliente.Id, hoje.Year),
                Canal: ReminderChannel.WhatsApp,
                Mensagem: TextosDeLembrete.MotivoDoAniversario(cliente.NomeExibicao),
                Evento: _eventos.Aniversario(cliente, oficina)), ct);

            if (lembrete is not null) criados.Add(lembrete.Id);
        }

        if (criados.Count == 0) return;

        await _uow.CommitAsync(ct);

        await _lembretes.VincularMensagensAsync(tenantId, criados, ct);
        await _db.SaveChangesAsync(ct);

        _log.LogInformation("Aniversário: {Qtd} felicitação(ões) gerada(s) no tenant {TenantId}.", criados.Count, tenantId);
    }

    /// <summary>
    /// É hoje o aniversário? Comparação por MÊS e DIA.
    ///
    /// <b>REGRA DE 29/02 (decidida, não acidental): em ano comum a felicitação sai em 28/02.</b>
    /// Sem regra nenhuma, quem nasceu em 29/02 receberia parabéns uma vez a cada quatro anos.
    /// Entre as duas convenções possíveis:
    /// <list type="bullet">
    ///   <item><b>28/02 (escolhida)</b> — é o último dia existente de fevereiro, então a mensagem
    ///   chega AINDA no mês que a pessoa chama de "meu mês", e nunca depois de a data já ter
    ///   passado para ela;</item>
    ///   <item>01/03 — é o critério civil para contagem de prazos, e faz sentido num cartório.
    ///   Numa felicitação, chega um dia atrasado.</item>
    /// </list>
    /// Trocar de convenção é mudar <c>Day: 28</c> por <c>Day: 1</c> e <c>Month: 2</c> por
    /// <c>Month: 3</c> na segunda condição — e os casos de
    /// <c>BirthdayJob_EhHoje_CobreOAnoBissexto</c> acusam a troca.
    ///
    /// <b>E NÃO SE MONTA DATA AQUI.</b> A tentação é construir "o aniversário deste ano"
    /// (<c>new DateOnly(hoje.Year, nascimento.Month, nascimento.Day)</c>) e comparar — e isso estoura
    /// com <c>ArgumentOutOfRangeException</c> exatamente no caso que esta regra existe para tratar,
    /// porque 29/02 não existe em ano comum. Daqui só saem comparações de <c>int</c>.
    /// </summary>
    public static bool EhHoje(DateOnly nascimento, DateOnly hoje)
    {
        if (nascimento.Month == hoje.Month && nascimento.Day == hoje.Day) return true;
        return nascimento is { Month: 2, Day: 29 }
               && hoje is { Month: 2, Day: 28 }
               && !DateTime.IsLeapYear(hoje.Year);
    }
}
