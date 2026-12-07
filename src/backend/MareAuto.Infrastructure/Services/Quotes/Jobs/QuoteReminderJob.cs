using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.ServiceOrders;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Quotes.Jobs;

/// <summary>
/// ORC-04 — lembrete do orçamento sem resposta: passadas <c>QuoteReminderHours</c> do envio
/// (24 h por padrão; <c>null</c> desliga), o cliente recebe UMA cobrança gentil pelo mesmo link
/// (<c>quote.reminder</c>).
///
/// Três guardas fazem o "1× por orçamento" valer de verdade:
/// <list type="bullet">
///   <item><c>ReminderSentAt</c> gravado no próprio orçamento — reiniciar o processo não zera;</item>
///   <item>só orçamentos <c>Sent</c> (decidido, recusado ou vencido não recebe lembrete);</item>
///   <item>cliente que já respondeu (<c>CustomerRepliedAt</c> depois do envio) não é cobrado — ele
///   respondeu por WhatsApp em vez de clicar, e insistir soa a robô.</item>
/// </list>
///
/// Quem decide o canal, a janela de envio e o texto é o catálogo de NOTIFICACOES §3; aqui mora só a
/// decisão de QUANDO.
/// </summary>
public sealed class QuoteReminderJob : IScheduledJob
{
    public const int LotePorTenant = 100;

    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IActivityLogger _log;
    private readonly IServiceOrderService _os;
    private readonly QuoteService _quotes;
    private readonly ILogger<QuoteReminderJob> _logger;

    public QuoteReminderJob(AppDbContext db, IUnitOfWork uow, IActivityLogger log, IServiceOrderService os,
        QuoteService quotes, ILogger<QuoteReminderJob> logger)
    {
        _db = db;
        _uow = uow;
        _log = log;
        _os = os;
        _quotes = quotes;
        _logger = logger;
    }

    public string Key => "quote.reminder";

    public TimeSpan Interval => TimeSpan.FromMinutes(30);

    public async Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct)
    {
        var settings = await _db.TenantSettings.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct) ?? new TenantSettings { TenantId = tenantId };

        // `null` = lembrete desligado nas Configurações da oficina.
        if (settings.QuoteReminderHours is not { } horas || horas <= 0) return;

        var agora = DateTime.UtcNow;
        var limite = agora.AddHours(-horas);

        var candidatos = await _db.Quotes
            .Where(q => q.TenantId == tenantId
                        && q.Status == QuoteStatus.Sent
                        && q.ReminderSentAt == null
                        && q.SentAt != null && q.SentAt < limite
                        && (q.ValidUntil == null || q.ValidUntil > agora))
            .OrderBy(q => q.SentAt)
            .Take(LotePorTenant)
            .ToListAsync(ct);

        if (candidatos.Count == 0) return;

        var enviados = 0;
        foreach (var quote in candidatos)
        {
            var os = await _db.ServiceOrders.AsNoTracking()
                .FirstOrDefaultAsync(o => o.Id == quote.ServiceOrderId && o.TenantId == tenantId, ct);
            if (os is null || !os.EstaAberta) { quote.ReminderSentAt = agora; continue; }

            // O cliente já falou com a oficina depois do envio: não se cobra de novo.
            if (os.CustomerRepliedAt is { } respondeu && quote.SentAt is { } enviou && respondeu > enviou)
            {
                quote.ReminderSentAt = agora;
                continue;
            }

            var contexto = await _os.ContextoAsync(tenantId, os.Id, ct);
            if (contexto is null) continue;

            var itens = await _quotes.ItensAsync(tenantId, quote.Id, ct, rastrear: false);
            _db.AddEvent(new QuoteReminderEvent(contexto, _quotes.Contexto(os, quote, itens)));
            quote.ReminderSentAt = agora;

            _log.Log(tenantId, null, "Sistema", QuoteEventKeys.EntidadeQuote, quote.Id, "orcamento.lembrete",
                new { osId = os.Id, versao = quote.Version, horas, enviadoEm = quote.SentAt });
            enviados++;
        }

        await _uow.CommitAsync(ct);
        if (enviados > 0)
            _logger.LogInformation("Lembrete de orçamento: {Qtd} envio(s) no tenant {TenantId}.", enviados, tenantId);
    }
}
