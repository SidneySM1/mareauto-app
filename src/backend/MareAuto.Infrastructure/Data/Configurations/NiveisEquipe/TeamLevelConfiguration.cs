using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations.NiveisEquipe;

/// <summary>
/// Escada da equipe (NIVEIS §3.1).
///
/// <para>
/// <b>Por que (TenantId, Order) e (TenantId, Name) NÃO são únicos no banco.</b> A régua é salva
/// INTEIRA de uma vez (<c>PUT /api/niveis/equipe/niveis</c>, API §25.1), porque renomear, reordenar
/// e mexer no requisito é uma edição só. Trocar "Mecânico I" por "Mecânico II" de posição é um swap:
/// com índice único, o <c>SaveChanges</c> quebraria no meio da troca, já que o EF aplica os
/// <c>UPDATE</c> em sequência e não há <c>DEFERRABLE</c> aqui. A unicidade é conferida no
/// <c>NiveisEquipeService</c> antes de gravar, com mensagem em português dizendo qual nome repetiu.
/// </para>
/// </summary>
public sealed class TeamLevelConfiguration : IEntityTypeConfiguration<TeamLevel>
{
    public void Configure(EntityTypeBuilder<TeamLevel> b)
    {
        b.ToTable("team_levels");
        b.HasKey(x => x.Id);

        b.Property(x => x.Name).HasMaxLength(60).IsRequired();
        b.Property(x => x.Color).HasMaxLength(20);
        b.Property(x => x.RequirementsJson).ComoJsonb();
        b.Property(x => x.EffectsJson).ComoJsonb();

        // A escada é lida inteira e em ordem em toda tela que mostra nível.
        b.HasIndex(x => new { x.TenantId, x.Order });
        b.HasIndex(x => new { x.TenantId, x.IsActive });
    }
}
