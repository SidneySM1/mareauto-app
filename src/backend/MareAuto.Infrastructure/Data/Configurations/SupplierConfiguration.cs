using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class SupplierConfiguration : IEntityTypeConfiguration<Supplier>
{
    public void Configure(EntityTypeBuilder<Supplier> b)
    {
        b.ToTable("suppliers");
        b.HasKey(s => s.Id);

        b.Property(s => s.Name).HasMaxLength(160).IsRequired();
        b.Property(s => s.Document).HasMaxLength(14);
        b.Property(s => s.Phone).HasMaxLength(13);
        b.Property(s => s.Email).HasMaxLength(160);
        b.Property(s => s.ContactName).HasMaxLength(120);
        b.Property(s => s.SearchText).HasMaxLength(400).IsRequired();

        b.HasIndex(s => new { s.TenantId, s.Name });
        // Índice comum (não único): a unicidade de documento por oficina é checada no endpoint, que
        // devolve mensagem em português em vez de estourar violação de índice.
        b.HasIndex(s => new { s.TenantId, s.Document });
        b.HasIndex(s => s.SearchText);
    }
}
