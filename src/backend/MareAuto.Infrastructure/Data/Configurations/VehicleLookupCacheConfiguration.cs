using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class VehicleLookupCacheConfiguration : IEntityTypeConfiguration<VehicleLookupCache>
{
    public void Configure(EntityTypeBuilder<VehicleLookupCache> b)
    {
        b.ToTable("vehicle_lookup_cache");
        b.HasKey(c => c.Id);

        b.Property(c => c.Plate).HasMaxLength(10).IsRequired();
        b.Property(c => c.Provider).HasMaxLength(20).IsRequired();
        b.Property(c => c.ResultJson).ComoJsonb().IsRequired();
        b.Property(c => c.RawJson).ComoJsonb().IsRequired();

        b.HasIndex(c => new { c.TenantId, c.Plate }).IsUnique().HasDatabaseName("ux_vehicle_lookup_cache_tenant_plate");
    }
}
