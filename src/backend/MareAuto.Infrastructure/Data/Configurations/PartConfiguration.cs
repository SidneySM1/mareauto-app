using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class PartConfiguration : IEntityTypeConfiguration<Part>
{
    public void Configure(EntityTypeBuilder<Part> b)
    {
        b.ToTable("parts");
        b.HasKey(p => p.Id);

        // `xmin` (DOMINIO §1): duas pessoas mexendo no preço/saldo da mesma peça dão 409 conflito_edicao.
        b.ComXmin();

        b.Property(p => p.Sku).HasMaxLength(40).IsRequired();
        b.Property(p => p.Name).HasMaxLength(160).IsRequired();
        b.Property(p => p.Manufacturer).HasMaxLength(80);
        b.Property(p => p.ManufacturerCode).HasMaxLength(60);
        b.Property(p => p.Barcode).HasMaxLength(20);
        b.Property(p => p.Unit).HasMaxLength(10).IsRequired();
        b.Property(p => p.Location).HasMaxLength(40);
        b.Property(p => p.CostPrice).HasPrecision(12, 2);
        b.Property(p => p.SalePrice).HasPrecision(12, 2);
        b.Property(p => p.MarkupPercent).HasPrecision(6, 2);
        b.Property(p => p.AverageCost).HasPrecision(12, 2);
        b.Property(p => p.StockQuantity).HasPrecision(12, 3);
        b.Property(p => p.ReservedQuantity).HasPrecision(12, 3);
        b.Property(p => p.MinStockQuantity).HasPrecision(12, 3);
        b.Property(p => p.SearchText).HasMaxLength(800).IsRequired();

        b.Ignore(p => p.SaldoDisponivel);

        b.HasIndex(p => new { p.TenantId, p.Sku }).IsUnique();
        b.HasIndex(p => new { p.TenantId, p.IsActive, p.Name });
        b.HasIndex(p => p.SearchText);
        b.HasIndex(p => new { p.TenantId, p.Barcode });

        // Fornecedor preferido some da peça se o fornecedor for apagado; a peça continua.
        b.HasOne(p => p.PreferredSupplier)
            .WithMany()
            .HasForeignKey(p => p.PreferredSupplierId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
