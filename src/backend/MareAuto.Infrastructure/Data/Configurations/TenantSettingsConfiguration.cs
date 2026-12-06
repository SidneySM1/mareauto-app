using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class TenantSettingsConfiguration : IEntityTypeConfiguration<TenantSettings>
{
    public void Configure(EntityTypeBuilder<TenantSettings> b)
    {
        b.ToTable("tenant_settings");
        b.HasKey(s => s.Id);

        b.HasIndex(s => s.TenantId).IsUnique();

        b.Property(s => s.RadarDefaultQueueRole).HasConversion<string>().HasMaxLength(30);
        b.Property(s => s.GoogleReviewUrl).HasMaxLength(500);
        b.Property(s => s.DefaultHourlyRate).HasPrecision(12, 2);
        b.Property(s => s.MaxDiscountPercentWithoutApproval).HasPrecision(5, 2);
        b.Property(s => s.DepositPercentForParts).HasPrecision(5, 2);
        b.Property(s => s.ComplaintChipsJson).ComoJsonb();
    }
}
