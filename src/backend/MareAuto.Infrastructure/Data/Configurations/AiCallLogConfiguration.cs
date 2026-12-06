using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class AiCallLogConfiguration : IEntityTypeConfiguration<AiCallLog>
{
    public void Configure(EntityTypeBuilder<AiCallLog> b)
    {
        b.ToTable("ai_call_logs");
        b.HasKey(l => l.Id);

        // O painel de uso sempre lê "as últimas N do tenant" (API §16, kyllm/uso).
        b.HasIndex(l => new { l.TenantId, l.CreatedAt }).IsDescending(false, true);

        b.Property(l => l.UseCase).HasConversion<string>().HasMaxLength(30).IsRequired();
        b.Property(l => l.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(l => l.Model).HasMaxLength(40).IsRequired();
        b.Property(l => l.ErrorCode).HasMaxLength(40);
        b.Property(l => l.EntityType).HasMaxLength(50);
    }
}
