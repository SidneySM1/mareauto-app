using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class KitItemConfiguration : IEntityTypeConfiguration<KitItem>
{
    public void Configure(EntityTypeBuilder<KitItem> b)
    {
        b.ToTable("kit_items");
        b.HasKey(i => i.Id);

        b.Property(i => i.Quantity).HasPrecision(10, 3);
        b.Ignore(i => i.ReferenciaValida);

        b.HasIndex(i => new { i.TenantId, i.KitId });

        // Restrict: apagar um serviço/peça que está em kit é erro de uso — o endpoint desativa em vez de apagar.
        b.HasOne(i => i.ServiceCatalogItem)
            .WithMany()
            .HasForeignKey(i => i.ServiceCatalogItemId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(i => i.Part)
            .WithMany()
            .HasForeignKey(i => i.PartId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
