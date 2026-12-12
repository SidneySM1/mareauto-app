using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data;

/// <summary>DbSets do módulo <c>portfolio</c> (CONTEXTO §4.2). O <c>AppDbContext.cs</c> não é tocado.</summary>
public partial class AppDbContext
{
    public DbSet<PortfolioSettings> PortfolioSettings => Set<PortfolioSettings>();
}
