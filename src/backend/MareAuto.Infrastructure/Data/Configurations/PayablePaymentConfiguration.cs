using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary>
/// <c>payable_payments</c> (FIN-05) — as baixas. <c>IX(TenantId, PaidOn)</c> é o desembolso por
/// período, que é o que o relatório soma para fechar "entrou menos saiu".
/// </summary>
public sealed class PayablePaymentConfiguration : IEntityTypeConfiguration<PayablePayment>
{
    public void Configure(EntityTypeBuilder<PayablePayment> b)
    {
        b.ToTable("payable_payments");
        b.HasKey(p => p.Id);

        b.Property(p => p.Amount).HasPrecision(12, 2);
        b.Property(p => p.LateFee).HasPrecision(12, 2);
        b.Property(p => p.Discount).HasPrecision(12, 2);
        b.Property(p => p.CashOut).HasPrecision(12, 2);
        b.Property(p => p.Method).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(p => p.Status).HasConversion<string>().HasMaxLength(12).IsRequired();
        b.Property(p => p.Reference).HasMaxLength(120);
        b.Property(p => p.ReceiptFileKey).HasMaxLength(400);
        b.Property(p => p.Notes).HasMaxLength(500);

        b.HasOne(p => p.Payable)
            .WithMany()
            .HasForeignKey(p => p.PayableId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(p => new { p.TenantId, p.PayableId });
        b.HasIndex(p => new { p.TenantId, p.PaidOn });

        b.ComXmin();
    }
}
