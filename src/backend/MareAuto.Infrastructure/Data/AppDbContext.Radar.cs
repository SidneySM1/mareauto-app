using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data;

/// <summary>DbSet do módulo radar (PLANO §3.13). Partial: o <c>AppDbContext.cs</c> é da fundação.</summary>
public partial class AppDbContext
{
    public DbSet<RadarSuggestion> RadarSuggestions => Set<RadarSuggestion>();
}
