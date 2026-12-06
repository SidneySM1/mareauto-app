using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary><c>service_order_notes</c> (DOMINIO §2.6).</summary>
public sealed class ServiceOrderNoteConfiguration : IEntityTypeConfiguration<ServiceOrderNote>
{
    public void Configure(EntityTypeBuilder<ServiceOrderNote> b)
    {
        b.ToTable("service_order_notes");
        b.HasKey(n => n.Id);

        b.Property(n => n.Body).IsRequired();
        b.Property(n => n.AuthorName).HasMaxLength(120);
        b.Property(n => n.Visibility).HasConversion<string>().HasMaxLength(20).IsRequired();

        b.HasIndex(n => new { n.TenantId, n.ServiceOrderId });
    }
}
