using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class BranchConfiguration : IEntityTypeConfiguration<Branch>
{
    public void Configure(EntityTypeBuilder<Branch> b)
    {
        b.ToTable("branches");
        b.HasKey(x => x.Id);

        b.Property(x => x.Name).HasMaxLength(120).IsRequired();
        b.Property(x => x.Phone).HasMaxLength(13);
        b.Property(x => x.Street).HasMaxLength(160);
        b.Property(x => x.Number).HasMaxLength(20);
        b.Property(x => x.Complement).HasMaxLength(80);
        b.Property(x => x.District).HasMaxLength(80);
        b.Property(x => x.City).HasMaxLength(80);
        b.Property(x => x.State).HasMaxLength(2);
        b.Property(x => x.ZipCode).HasMaxLength(8);

        b.HasIndex(x => new { x.TenantId, x.IsDefault });
    }
}
