using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class CustomerConsentConfiguration : IEntityTypeConfiguration<CustomerConsent>
{
    public void Configure(EntityTypeBuilder<CustomerConsent> b)
    {
        b.ToTable("customer_consents");
        b.HasKey(c => c.Id);

        b.Property(c => c.Channel).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(c => c.Purpose).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(c => c.Source).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(c => c.EvidenceText).HasMaxLength(300);
        b.Property(c => c.Ip).HasMaxLength(45);

        // Vale o registro mais recente por (canal, finalidade) — DOMINIO §2.3; o índice serve
        // exatamente a essa leitura.
        b.HasIndex(c => new { c.TenantId, c.CustomerId, c.Channel, c.Purpose, c.CreatedAt })
            .IsDescending(false, false, false, false, true);
    }
}
