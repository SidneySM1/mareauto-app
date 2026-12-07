using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Finance.Jobs;

/// <summary>
/// Inadimplência (FIN-03): vira <c>Pending</c> → <c>Overdue</c> no que passou do vencimento e manda a
/// cobrança amigável em D+3 e D+10, no máximo 2 avisos por parcela.
///
/// DUAS COISAS NO MESMO JOB de propósito: o painel de inadimplência e o aviso precisam enxergar o
/// MESMO recorte. Se a virada do status fosse de uma tela e o aviso de um job, uma parcela apareceria
/// como vencida sem nunca ter sido cobrada (ou o contrário) dependendo de quem abriu a tela primeiro.
///
/// Roda de hora em hora e não uma vez ao dia: o <c>SchedulerWorker</c> da fundação passa o
/// <c>localNow</c> no fuso do tenant, e a guarda de "um aviso por dia por parcela" é
/// <c>Receivable.LastReminderAt</c> — então repetir é inofensivo e a cobrança sai no mesmo dia mesmo
/// que o processo tenha sido reiniciado na hora do lote.
///
/// A JANELA DE ENVIO é do módulo <c>mensagens</c>: o evento é publicado aqui e o
/// <c>SendWindowCalculator</c> agenda para a janela do cliente (RN-34). Este job não olha a hora.
/// </summary>
public sealed class ReceivableOverdueJob : IScheduledJob
{
    /// <summary>Teto de avisos por execução — um lote grande não pode monopolizar o tick.</summary>
    public const int TetoPorExecucao = 50;

    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IReceivableService _parcelas;
    private readonly ILogger<ReceivableOverdueJob> _log;

    public ReceivableOverdueJob(AppDbContext db, IUnitOfWork uow, IReceivableService parcelas,
        ILogger<ReceivableOverdueJob> log)
    {
        _db = db;
        _uow = uow;
        _parcelas = parcelas;
        _log = log;
    }

    public string Key => "finance.receivable_overdue";

    public TimeSpan Interval => TimeSpan.FromHours(1);

    public async Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct)
    {
        // Módulo desligado: nada a fazer (as parcelas que existirem ficam como estão).
        var settings = await _db.TenantSettings.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
        if (settings is not { FinanceEnabled: true }) return;

        // "Hoje" é o dia LOCAL da oficina: o vencimento é DateOnly e não pode virar à meia-noite UTC.
        var hoje = DateOnly.FromDateTime(localNow);

        var viradas = await _parcelas.MarcarVencidasAsync(tenantId, hoje, ct);

        var aAvisar = await _parcelas.ParaAvisarAsync(tenantId, hoje, ct);
        var avisadas = 0;
        foreach (var parcela in aAvisar.Take(TetoPorExecucao))
        {
            if (await _parcelas.PrepararAvisoAsync(parcela, manual: false, ct)) avisadas++;
        }

        if (viradas == 0 && avisadas == 0) return;

        await _uow.CommitAsync(ct);
        _log.LogInformation("Financeiro: {Viradas} parcela(s) marcada(s) como vencida(s) e {Avisadas} cobrança(s) enviada(s) no tenant {TenantId}.",
            viradas, avisadas, tenantId);
    }

    /// <summary>
    /// Parcelas em aberto e vencidas de um tenant — o recorte do painel de inadimplência, exposto
    /// aqui para o teste do job e o endpoint usarem a mesma consulta.
    /// </summary>
    public static IQueryable<Receivable> Vencidas(AppDbContext db, Guid tenantId, DateOnly hoje) =>
        db.Receivables.AsNoTracking()
            .Where(r => r.TenantId == tenantId
                        && (r.Status == Domain.Enums.ReceivableStatus.Overdue
                            || (r.Status == Domain.Enums.ReceivableStatus.Pending && r.DueDate < hoje))
                        && r.Amount > r.PaidAmount)
            .OrderBy(r => r.DueDate);
}
