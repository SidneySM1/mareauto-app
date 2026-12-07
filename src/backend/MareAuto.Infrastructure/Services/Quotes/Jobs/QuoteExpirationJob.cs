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
/// RN-18 / ORC-04 — marca <c>Expired</c> todo orçamento que segue <c>Sent</c> depois de
/// <c>ValidUntil</c>, e publica <c>quote.expired</c> para a Recepção e o Comercial decidirem entre
/// renovar a validade, fazer nova versão ou liberar o veículo sem serviço.
///
/// Executado pelo <c>SchedulerWorker</c> da fundação (tick de 1 min, por tenant). O intervalo é de
/// uma hora: a validade é contada em dias, então varrer de hora em hora é mais do que suficiente e
/// não enche o banco de consulta.
///
/// IDEMPOTENTE por construção: a consulta só pega <c>Status == Sent</c>, e o próprio job move o
/// status — rodar duas vezes no mesmo minuto não publica o evento duas vezes. O status da OS NÃO é
/// tocado: o carro pode estar no pátio, e a decisão de liberar (T17) ou cancelar (T18) é da equipe.
/// </summary>
public sealed class QuoteExpirationJob : IScheduledJob
{
    /// <summary>Quantos orçamentos por tenant em cada passada (o resto espera a próxima hora).</summary>
    public const int LotePorTenant = 200;

    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IActivityLogger _log;
    private readonly IServiceOrderService _os;
    private readonly QuoteService _quotes;
    private readonly ILogger<QuoteExpirationJob> _logger;

    public QuoteExpirationJob(AppDbContext db, IUnitOfWork uow, IActivityLogger log, IServiceOrderService os,
        QuoteService quotes, ILogger<QuoteExpirationJob> logger)
    {
        _db = db;
        _uow = uow;
        _log = log;
        _os = os;
        _quotes = quotes;
        _logger = logger;
    }

    public string Key => "quote.expiration";

    public TimeSpan Interval => TimeSpan.FromHours(1);

    public async Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct)
    {
        var agora = DateTime.UtcNow;

        var vencidos = await _db.Quotes
            .Where(q => q.TenantId == tenantId
                        && q.Status == QuoteStatus.Sent
                        && q.ValidUntil != null && q.ValidUntil < agora)
            .OrderBy(q => q.ValidUntil)
            .Take(LotePorTenant)
            .ToListAsync(ct);

        if (vencidos.Count == 0) return;

        var publicados = 0;
        foreach (var quote in vencidos)
        {
            // A OS pode ter sido cancelada/entregue nesse meio-tempo: não se avisa sobre OS fechada.
            var os = await _db.ServiceOrders
                .FirstOrDefaultAsync(o => o.Id == quote.ServiceOrderId && o.TenantId == tenantId, ct);
            if (os is null || !os.EstaAberta)
            {
                quote.Status = QuoteStatus.Expired;
                continue;
            }

            quote.Status = QuoteStatus.Expired;

            _log.Log(tenantId, null, "Sistema", QuoteEventKeys.EntidadeQuote, quote.Id, "orcamento.expirado",
                new { osId = os.Id, versao = quote.Version, validaAte = quote.ValidUntil, total = quote.Total });

            var contexto = await _os.ContextoAsync(tenantId, os.Id, ct);
            if (contexto is null) continue;

            var itens = await _quotes.ItensAsync(tenantId, quote.Id, ct, rastrear: false);
            _db.AddEvent(new QuoteExpiredEvent(contexto, _quotes.Contexto(os, quote, itens)));
            publicados++;
        }

        await _uow.CommitAsync(ct);
        _logger.LogInformation("Orçamentos vencidos: {Vencidos} marcados, {Avisos} aviso(s) no tenant {TenantId}.",
            vencidos.Count, publicados, tenantId);
    }
}
