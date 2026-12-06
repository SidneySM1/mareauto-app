using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class CustomerContactConfiguration : IEntityTypeConfiguration<CustomerContact>
{
    public void Configure(EntityTypeBuilder<CustomerContact> b)
    {
        b.ToTable("customer_contacts");
        b.HasKey(c => c.Id);

        b.Property(c => c.Name).HasMaxLength(120).IsRequired();
        b.Property(c => c.RoleLabel).HasMaxLength(60);
        b.Property(c => c.Phone).HasMaxLength(13).IsRequired();
        b.Property(c => c.Email).HasMaxLength(160);
        b.Property(c => c.Notes).HasMaxLength(500);

        b.HasIndex(c => new { c.TenantId, c.CustomerId });
        // Destinatário alternativo pelo telefone (webhook de entrada casa o número com o contato).
        b.HasIndex(c => new { c.TenantId, c.Phone });
    }
}
