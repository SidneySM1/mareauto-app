using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class ActivityLogConfiguration : IEntityTypeConfiguration<ActivityLog>
{
    public void Configure(EntityTypeBuilder<ActivityLog> b)
    {
        b.ToTable("activity_logs");
        b.HasKey(l => l.Id);

        b.Property(l => l.EntityType).HasMaxLength(40).IsRequired();
        b.Property(l => l.Action).HasMaxLength(40).IsRequired();
        b.Property(l => l.ActorName).HasMaxLength(120).IsRequired();
        b.Property(l => l.Ip).HasMaxLength(45);
        b.Property(l => l.ChangesJson).ComoJsonb();

        b.HasIndex(l => new { l.TenantId, l.EntityType, l.EntityId, l.At }).IsDescending(false, false, false, true);
        b.HasIndex(l => new { l.TenantId, l.ActorId, l.At }).IsDescending(false, false, true);
    }
}
