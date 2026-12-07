using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations.NiveisEquipe;

/// <summary>
/// Histórico de nível da equipe (NIVEIS §3.1). Só append: nenhuma rota atualiza nem apaga linha
/// daqui. A leitura é sempre "o histórico de UMA pessoa, do mais recente para o mais antigo" — é o
/// índice abaixo.
/// </summary>
public sealed class TeamLevelHistoryConfiguration : IEntityTypeConfiguration<TeamLevelHistory>
{
    public void Configure(EntityTypeBuilder<TeamLevelHistory> b)
    {
        b.ToTable("team_level_history");
        b.HasKey(x => x.Id);

        b.Property(x => x.Reason).HasMaxLength(400).IsRequired();
        b.Property(x => x.ActorName).HasMaxLength(120).IsRequired();

        b.HasIndex(x => new { x.TenantId, x.UserId, x.ChangedAt });
    }
}
