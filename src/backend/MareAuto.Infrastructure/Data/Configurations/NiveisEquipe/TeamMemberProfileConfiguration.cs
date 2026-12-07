using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations.NiveisEquipe;

/// <summary>
/// Perfil de nível da pessoa (NIVEIS §3.1).
///
/// <para>
/// <c>UX(TenantId, UserId)</c> é o que torna o 1:1 verdadeiro: o cálculo faz UPSERT por pessoa, e
/// dois perfis para o mesmo usuário dariam dois níveis diferentes dependendo de qual a tela lesse
/// primeiro. É a única garantia de banco que este módulo realmente precisa.
/// </para>
///
/// <para>
/// O índice de <see cref="TeamMemberProfile.SuggestedLevelId"/> existe para
/// <c>GET /api/niveis/equipe/pendentes</c>. Ele é COMPLETO e poderia ser parcial
/// (<c>WHERE suggested_level_id IS NOT NULL</c>, que é a minoria das linhas): o agente deixou
/// completo porque as notas do integrador afirmavam que o SQLite dos testes não aceita
/// <c>HasFilter</c> — **afirmação falsa, corrigida em 07/12/2026** (o SQLite tem índice parcial
/// desde a 3.8.0, e `CustomerConfiguration`/`NotificationConfiguration` já usam, sem guarda de
/// provedor). Fica completo porque está correto — só mais largo que precisava; trocar é melhoria,
/// não correção.
/// </para>
/// </summary>
public sealed class TeamMemberProfileConfiguration : IEntityTypeConfiguration<TeamMemberProfile>
{
    public void Configure(EntityTypeBuilder<TeamMemberProfile> b)
    {
        b.ToTable("team_member_profiles");
        b.HasKey(x => x.Id);

        b.Property(x => x.Notes).HasMaxLength(500);
        b.Property(x => x.SuggestedReason).HasMaxLength(400);
        b.Property(x => x.MetricsJson).ComoJsonb();

        // Percentuais: 0–100 com uma casa basta, e `decimal(6,2)` ainda cabe 9999,99 para a
        // aderência de quem apontou muito mais tempo que o padrão (acontece, e precisa aparecer).
        b.Property(x => x.TimeAdherencePercent).HasPrecision(6, 2);
        b.Property(x => x.WarrantyReturnPercent).HasPrecision(6, 2);
        b.Property(x => x.ChecklistCompletePercent).HasPrecision(6, 2);
        b.Property(x => x.OnTimePercent).HasPrecision(6, 2);
        b.Property(x => x.NpsAverage).HasPrecision(4, 2);

        b.HasIndex(x => new { x.TenantId, x.UserId }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.TeamLevelId });
        b.HasIndex(x => new { x.TenantId, x.SuggestedLevelId });
    }
}
