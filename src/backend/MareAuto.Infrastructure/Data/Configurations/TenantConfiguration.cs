using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> b)
    {
        b.ToTable("tenants");
        b.HasKey(t => t.Id);

        b.Property(t => t.Name).HasMaxLength(160).IsRequired();
        b.Property(t => t.TradeName).HasMaxLength(160);
        b.Property(t => t.Document).HasMaxLength(14);
        b.Property(t => t.Phone).HasMaxLength(13);
        b.Property(t => t.Email).HasMaxLength(160);
        b.Property(t => t.Street).HasMaxLength(160);
        b.Property(t => t.Number).HasMaxLength(20);
        b.Property(t => t.Complement).HasMaxLength(80);
        b.Property(t => t.District).HasMaxLength(80);
        b.Property(t => t.City).HasMaxLength(80);
        b.Property(t => t.State).HasMaxLength(2);
        b.Property(t => t.ZipCode).HasMaxLength(8);
        b.Property(t => t.LogoUrl).HasMaxLength(500);
        b.Property(t => t.Timezone).HasMaxLength(60).IsRequired();
        b.Property(t => t.Slug).HasMaxLength(40).IsRequired();
        b.Property(t => t.PublicTokenVersion).HasDefaultValue(1);

        b.HasIndex(t => t.Slug).IsUnique();

        b.HasOne(t => t.Settings)
            .WithOne()
            .HasForeignKey<TenantSettings>(s => s.TenantId)
            .OnDelete(DeleteBehavior.Cascade);

        b.Ignore(t => t.NomeExibicao);
    }
}
