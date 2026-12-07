using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Reports.Jobs;

/// <summary>
/// Resumo da semana, segunda-feira às 08:00 do fuso da oficina (REL-03, P2; NOTIFICACOES §6).
/// Compara a semana fechada (segunda a domingo anteriores) com a anterior.
///
/// Desligado por padrão (<c>WeeklySummaryEnabled = false</c>): o diário já é bastante mensagem, e
/// quem quer o semanal liga nas Configurações. Mesma idempotência do diário —
/// <c>ScheduledReportRun(weekly, data da segunda)</c>.
/// </summary>
public sealed class WeeklySummaryJob : IScheduledJob
{
    /// <summary>Hora local do disparo (NOTIFICACOES §6). Sem parâmetro próprio em <c>TenantSettings</c>.</summary>
    public static readonly TimeOnly Horario = new(8, 0);

    /// <summary>Janela do disparo, em minutos.</summary>
    public const int MinutosDeJanela = 60;

    private readonly AppDbContext _db;
    private readonly ISummaryService _resumos;

    public WeeklySummaryJob(AppDbContext db, ISummaryService resumos)
    {
        _db = db;
        _resumos = resumos;
    }

    public string Key => "relatorios.weekly_summary";

    public TimeSpan Interval => TimeSpan.FromMinutes(10);

    public async Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct)
    {
        if (localNow.DayOfWeek != DayOfWeek.Monday) return;

        var agora = TimeOnly.FromDateTime(localNow);
        if (agora < Horario || agora >= Horario.AddMinutes(MinutosDeJanela)) return;

        var settings = await _db.TenantSettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
        if (settings is null || !settings.WeeklySummaryEnabled) return;

        await _resumos.EnviarSemanalAsync(tenantId, DateOnly.FromDateTime(localNow), manual: false, ct);
    }
}
