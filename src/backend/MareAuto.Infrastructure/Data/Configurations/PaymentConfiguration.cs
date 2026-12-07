using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary>
/// <c>payments</c> (DOMINIO §2.17). Sem FK nenhuma: OS, cliente, parcela e usuário são Guid solto de
/// outros módulos (PLANO §3) — o integrador acrescenta as FKs na migration única.
/// </summary>
public sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> b)
    {
        b.ToTable("payments");
        b.HasKey(p => p.Id);

        b.Property(p => p.Kind).HasConversion<string>().HasMaxLength(12).IsRequired();
        b.Property(p => p.Method).HasConversion<string>().HasMaxLength(12).IsRequired();
        b.Property(p => p.Status).HasConversion<string>().HasMaxLength(12).IsRequired();

        b.Property(p => p.Amount).HasPrecision(12, 2);
        b.Property(p => p.NetAmount).HasPrecision(12, 2);
        b.Property(p => p.FeeAmount).HasPrecision(12, 2);
        b.Property(p => p.ChangeGiven).HasPrecision(12, 2);
        b.Property(p => p.FeePercent).HasPrecision(5, 2);

        b.Property(p => p.Reference).HasMaxLength(80);
        b.Property(p => p.Notes).HasMaxLength(500);

        // Aba Financeiro da OS e a soma de PaidTotal: sempre "os pagamentos desta OS, do mais novo".
        b.HasIndex(p => new { p.TenantId, p.ServiceOrderId, p.PaidAt }).IsDescending(false, false, true);

        // Resumo do dia por forma (GET /api/financeiro/resumo?data=).
        b.HasIndex(p => new { p.TenantId, p.PaidAt }).IsDescending(false, true);

        // Painel do cliente e a quitação de parcela.
        b.HasIndex(p => new { p.TenantId, p.CustomerId });
        b.HasIndex(p => new { p.TenantId, p.ReceivableId });

        // UM estorno por pagamento: é esta linha que impede estornar duas vezes a mesma entrada se
        // dois cliques chegarem juntos (o serviço checa antes, o índice garante).
        b.HasIndex(p => new { p.TenantId, p.RefundOfPaymentId }).IsUnique();
    }
}
