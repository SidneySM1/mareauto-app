using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary>
/// <c>service_orders</c> (DOMINIO §2.6). Tem <c>xmin</c> (via <c>ComXmin()</c>, que só vale no
/// PostgreSQL e deixa o SQLite dos testes em paz) e as navegações APENAS para entidades do próprio
/// módulo: cliente, veículo, mecânico, baia, agendamento e sugestão do Radar ficam como Guid solto
/// e viram FK na migration única do integrador (PLANO §3).
/// </summary>
public sealed class ServiceOrderConfiguration : IEntityTypeConfiguration<ServiceOrder>
{
    public void Configure(EntityTypeBuilder<ServiceOrder> b)
    {
        b.ToTable("service_orders");
        b.HasKey(o => o.Id);
        b.ComXmin();

        b.Property(o => o.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(o => o.Origin).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(o => o.Priority).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(o => o.QueueRole).HasConversion<string>().HasMaxLength(20);
        b.Property(o => o.PaymentStatus).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(o => o.FiscalDocumentType).HasConversion<string>().HasMaxLength(20).IsRequired();

        b.Property(o => o.CustomerComplaint).IsRequired();
        b.Property(o => o.CancelReason).HasMaxLength(200);
        b.Property(o => o.FiscalDocumentNumber).HasMaxLength(60);
        b.Property(o => o.FiscalDocumentUrl).HasMaxLength(500);
        b.Property(o => o.SearchText).HasMaxLength(400);

        b.Property(o => o.DiagnosisJson).ComoJsonb();
        b.Property(o => o.DeliveryDraftJson).ComoJsonb();

        foreach (var dinheiro in new[]
                 {
                     nameof(ServiceOrder.LaborTotal), nameof(ServiceOrder.PartsTotal), nameof(ServiceOrder.FeesTotal),
                     nameof(ServiceOrder.ThirdPartyTotal), nameof(ServiceOrder.DiscountTotal), nameof(ServiceOrder.Total),
                     nameof(ServiceOrder.PaidTotal),
                 })
            b.Property<decimal>(dinheiro).HasPrecision(12, 2);

        // OS-01: número sequencial único por oficina (a sequência é a NumberSequence da fundação).
        b.HasIndex(o => new { o.TenantId, o.Number }).IsUnique().HasDatabaseName("ux_service_orders_tenant_number");

        b.HasIndex(o => new { o.TenantId, o.Status });
        b.HasIndex(o => new { o.TenantId, o.VehicleId });
        b.HasIndex(o => new { o.TenantId, o.CustomerId });
        b.HasIndex(o => new { o.TenantId, o.LeadMechanicId });
        b.HasIndex(o => new { o.TenantId, o.PromisedAt });
        b.HasIndex(o => new { o.TenantId, o.DeliveredAt });
        b.HasIndex(o => new { o.TenantId, o.LastStatusChangeAt });
        b.HasIndex(o => o.SearchText);

        // Histórico, notas, anexos, aceites e contatos morrem com a OS (são partes dela).
        b.HasMany(o => o.StatusHistory).WithOne(h => h.ServiceOrder!).HasForeignKey(h => h.ServiceOrderId)
            .OnDelete(DeleteBehavior.Cascade);
        b.HasMany(o => o.Notes).WithOne(n => n.ServiceOrder!).HasForeignKey(n => n.ServiceOrderId)
            .OnDelete(DeleteBehavior.Cascade);
        b.HasMany(o => o.Acceptances).WithOne(a => a.ServiceOrder!).HasForeignKey(a => a.ServiceOrderId)
            .OnDelete(DeleteBehavior.Cascade);
        b.HasMany(o => o.ContactAttempts).WithOne(c => c.ServiceOrder!).HasForeignKey(c => c.ServiceOrderId)
            .OnDelete(DeleteBehavior.Cascade);

        // Anexo é polimórfico: a navegação existe pelo atalho ServiceOrderId, que é NULO em anexo de
        // outra entidade — por isso SetNull, e não Cascade.
        b.HasMany(o => o.Attachments).WithOne(a => a.ServiceOrder!).HasForeignKey(a => a.ServiceOrderId)
            .OnDelete(DeleteBehavior.SetNull);

        b.Ignore(o => o.EstaAberta);
        b.Ignore(o => o.Saldo);
    }
}
