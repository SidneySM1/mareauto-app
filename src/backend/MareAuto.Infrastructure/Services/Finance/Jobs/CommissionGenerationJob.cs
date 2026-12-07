using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Finance.Jobs;

/// <summary>
/// Gera as comissões das OS entregues (FIN-04).
///
/// POR QUE UM JOB E NÃO A CHAMADA NA ENTREGA: o gatilho de T26 está em
/// <c>DeliveryService.ConcluirAsync</c>, arquivo do módulo <c>os</c>, que este módulo não edita
/// (PLANO §3) — hoje aquele endpoint devolve <c>comissoes: 0</c> fixo. A fundação também não despacha
/// evento de domínio para handler no processo (o <c>IUnitOfWork</c> só entrega ao
/// <c>INotificationDispatcher</c>). Então o caminho que não depende de ninguém é este, exatamente
/// como o <c>WarrantyGenerationJob</c> do módulo <c>garantia</c> resolveu o mesmo problema.
///
/// Se o integrador ligar a chamada direta na entrega, o job não acha nada para fazer — a geração é
/// idempotente por item (índice único em <c>(TenantId, QuoteItemId)</c>).
///
/// A janela é curta de propósito: uma OS entregue há mais de <see cref="JanelaDeDias"/> dias sem
/// comissão não vai ganhar uma (não havia mão de obra, ou ninguém tem % configurado), e reavaliá-la
/// para sempre seria consulta a cada tick sem resultado.
/// </summary>
public sealed class CommissionGenerationJob : IScheduledJob
{
    public const int JanelaDeDias = 7;

    public const int TetoPorExecucao = 50;

    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly ICommissionService _comissoes;
    private readonly ILogger<CommissionGenerationJob> _log;

    public CommissionGenerationJob(AppDbContext db, IUnitOfWork uow, ICommissionService comissoes,
        ILogger<CommissionGenerationJob> log)
    {
        _db = db;
        _uow = uow;
        _comissoes = comissoes;
        _log = log;
    }

    public string Key => "finance.commission_generation";

    public TimeSpan Interval => TimeSpan.FromMinutes(5);

    public async Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct)
    {
        var settings = await _db.TenantSettings.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
        // CommissionEnabled exige FinanceEnabled (DOMINIO §2.2).
        if (settings is not { FinanceEnabled: true, CommissionEnabled: true }) return;

        var desde = DateTime.UtcNow.AddDays(-JanelaDeDias);

        var osIds = await _db.ServiceOrders.AsNoTracking()
            .Where(o => o.TenantId == tenantId
                        && o.Status == ServiceOrderStatus.Delivered
                        && o.DeliveredAt != null
                        && o.DeliveredAt >= desde
                        && !_db.Commissions.Any(c => c.TenantId == tenantId && c.ServiceOrderId == o.Id))
            .OrderByDescending(o => o.DeliveredAt)
            .Take(TetoPorExecucao)
            .Select(o => o.Id)
            .ToListAsync(ct);

        if (osIds.Count == 0) return;

        var total = 0;
        foreach (var osId in osIds)
        {
            var novas = await _comissoes.GerarDaEntregaAsync(tenantId, osId, atorId: null, atorNome: "Sistema", ct);
            total += novas.Count;
        }

        if (total == 0) return;

        await _uow.CommitAsync(ct);
        _log.LogInformation("Financeiro: {Total} comissão(ões) gerada(s) no tenant {TenantId}.", total, tenantId);
    }
}
