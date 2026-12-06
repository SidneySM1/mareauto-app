using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary>
/// <c>satisfaction_surveys</c> (DOMINIO §2.18). Sem FK nenhuma: <c>ServiceOrderId</c>,
/// <c>CustomerId</c> e <c>MechanicId</c> são Guid solto para outros módulos (PLANO §3).
/// </summary>
public sealed class SatisfactionSurveyConfiguration : IEntityTypeConfiguration<SatisfactionSurvey>
{
    public void Configure(EntityTypeBuilder<SatisfactionSurvey> b)
    {
        b.ToTable("satisfaction_surveys");
        b.HasKey(s => s.Id);

        b.Property(s => s.Sentiment).HasMaxLength(10);
        b.Property(s => s.Comment).HasMaxLength(2000);
        b.Property(s => s.FollowUpNotes).HasMaxLength(1000);

        // Uma pesquisa por OS (DOMINIO §2.18 `UX`, com TenantId por DOMINIO §1). É esta linha que
        // torna o SurveySendJob idempotente mesmo se dois ticks correrem juntos.
        b.HasIndex(s => new { s.TenantId, s.ServiceOrderId }).IsUnique();

        // Lista por período (API §19) e NPS do período: o filtro é sempre por data de resposta.
        b.HasIndex(s => new { s.TenantId, s.AnsweredAt }).IsDescending(false, true);
        b.HasIndex(s => new { s.TenantId, s.CustomerId });
        b.HasIndex(s => new { s.TenantId, s.MechanicId });

        // Destaque das notas baixas sem retorno (TELAS §3.23). Índice comum, não parcial: o filtro
        // parcial não passa no SQLite dos testes e aqui o ganho seria irrelevante.
        b.HasIndex(s => new { s.TenantId, s.FollowUpRequired });

        // Fila do job: entre as pesquisas criadas, quais ainda não foram respondidas.
        b.HasIndex(s => new { s.TenantId, s.SentAt });
    }
}
