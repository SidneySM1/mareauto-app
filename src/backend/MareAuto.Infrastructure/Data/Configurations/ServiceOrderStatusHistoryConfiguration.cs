using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary><c>service_order_status_history</c> (DOMINIO §2.6). Índice por (OS, data) — é a leitura da timeline.</summary>
public sealed class ServiceOrderStatusHistoryConfiguration : IEntityTypeConfiguration<ServiceOrderStatusHistory>
{
    public void Configure(EntityTypeBuilder<ServiceOrderStatusHistory> b)
    {
        b.ToTable("service_order_status_history");
        b.HasKey(h => h.Id);

        b.Property(h => h.FromStatus).HasConversion<string>().HasMaxLength(20);
        b.Property(h => h.ToStatus).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(h => h.ActorName).HasMaxLength(120).IsRequired();
        b.Property(h => h.Note).HasMaxLength(300);

        b.HasIndex(h => new { h.TenantId, h.ServiceOrderId, h.At });
    }
}
