namespace MareAuto.Domain.Abstractions;

/// <summary>
/// Regra de tempo de um módulo (lembretes, expirações, resumos), executada pelo
/// <c>SchedulerWorker</c> da fundação a cada tick de 1 min, por tenant ativo, respeitando
/// <see cref="Interval"/> (NOTIFICACOES §6–7). Registrar em <c>Add&lt;Modulo&gt;()</c> como
/// <c>IScheduledJob</c>. A idempotência é do job (ex.: <c>ScheduledReportRun</c>, <c>DedupeKey</c>).
/// </summary>
public interface IScheduledJob
{
    /// <summary>Identificador estável (ex.: <c>os.stale</c>, <c>quote.expiration</c>).</summary>
    string Key { get; }

    /// <summary>Intervalo mínimo entre execuções para o mesmo tenant.</summary>
    TimeSpan Interval { get; }

    /// <summary>
    /// Executa para um tenant. <paramref name="localNow"/> já está no fuso do tenant
    /// (<c>Tenant.Timezone</c>); o filtro global do <c>AppDbContext</c> já está recortado para o tenant.
    /// </summary>
    Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct);
}
