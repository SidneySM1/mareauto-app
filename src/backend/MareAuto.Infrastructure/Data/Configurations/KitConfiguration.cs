using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class KitConfiguration : IEntityTypeConfiguration<Kit>
{
    public void Configure(EntityTypeBuilder<Kit> b)
    {
        b.ToTable("kits");
        b.HasKey(k => k.Id);

        b.Property(k => k.Code).HasMaxLength(20).IsRequired();
        b.Property(k => k.Name).HasMaxLength(160).IsRequired();
        b.Property(k => k.SearchText).HasMaxLength(400).IsRequired();

        b.HasIndex(k => new { k.TenantId, k.Code }).IsUnique();
        b.HasIndex(k => new { k.TenantId, k.IsActive, k.Name });
        b.HasIndex(k => k.SearchText);

        // Apagar o kit leva as linhas; sem kit elas não significam nada.
        b.HasMany(k => k.Items)
            .WithOne(i => i.Kit!)
            .HasForeignKey(i => i.KitId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
