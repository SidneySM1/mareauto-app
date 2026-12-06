using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data;

/// <summary>DbSet do módulo pesquisa (PLANO §3.18). Partial: o <c>AppDbContext.cs</c> é do integrador.</summary>
public partial class AppDbContext
{
    public DbSet<SatisfactionSurvey> SatisfactionSurveys => Set<SatisfactionSurvey>();
}
