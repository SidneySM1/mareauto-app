using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class BayConfiguration : IEntityTypeConfiguration<Bay>
{
    public void Configure(EntityTypeBuilder<Bay> b)
    {
        b.ToTable("bays");
        b.HasKey(x => x.Id);

        b.Property(x => x.Name).HasMaxLength(60).IsRequired();
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(20).IsRequired();

        // Nome único por filial: "Rampa 1" duas vezes é erro de digitação, não duas rampas.
        b.HasIndex(x => new { x.TenantId, x.BranchId, x.Name }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.IsActive, x.SortOrder });
    }
}
