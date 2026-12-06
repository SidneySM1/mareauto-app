using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data;

/// <summary>DbSets da fundação (PLANO §3.1). Cada módulo tem o seu <c>AppDbContext.&lt;Modulo&gt;.cs</c>.</summary>
public partial class AppDbContext
{
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<TenantSettings> TenantSettings => Set<TenantSettings>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<AppUser> AppUsers => Set<AppUser>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<ActivityLog> ActivityLogs => Set<ActivityLog>();
    public DbSet<NumberSequence> NumberSequences => Set<NumberSequence>();
}
