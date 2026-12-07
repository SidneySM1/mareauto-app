using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data;

/// <summary>
/// DbSet do módulo relatorios (PLANO §3.19). Partial: o <c>AppDbContext.cs</c> é da fundação.
///
/// É o único DbSet do módulo — relatório não guarda dado, LÊ o dos outros. A única tabela que ele
/// escreve é a marca de "este resumo já foi enviado hoje".
/// </summary>
public partial class AppDbContext
{
    public DbSet<ScheduledReportRun> ScheduledReportRuns => Set<ScheduledReportRun>();
}
