using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data;

/// <summary>
/// DbSets do LADO EQUIPE do módulo <c>niveis</c> (NIVEIS §3). Partial: o <c>AppDbContext.cs</c> da
/// fundação não é tocado, e o lado cliente declara os seus em <c>AppDbContext.NiveisCliente.cs</c> —
/// dois arquivos para dois donos, no mesmo contexto.
/// </summary>
public partial class AppDbContext
{
    public DbSet<TeamLevel> TeamLevels => Set<TeamLevel>();
    public DbSet<TeamMemberProfile> TeamMemberProfiles => Set<TeamMemberProfile>();
    public DbSet<TeamLevelHistory> TeamLevelHistory => Set<TeamLevelHistory>();
}
