using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data;

/// <summary>DbSets do módulo <c>integracoes</c> (PLANO §3.15). Partial — o <c>AppDbContext.cs</c> não é tocado.</summary>
public partial class AppDbContext
{
    public DbSet<IntegrationSetting> IntegrationSettings => Set<IntegrationSetting>();
    public DbSet<AiCallLog> AiCallLogs => Set<AiCallLog>();
}
