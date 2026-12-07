using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary>
/// <c>payment_charges</c> (DOMINIO §2.17b). Sem FK, como o resto do módulo: o integrador
/// acrescenta na migration única (PLANO §3).
///
/// O índice único "uma cobrança VIVA por OS" é parcial (<c>WHERE status = 'Pending'</c>) e por isso
/// é escrito à mão na migration: <c>HasFilter</c> não existe no provedor SQLite dos testes.
/// </summary>
public sealed class PaymentChargeConfiguration : IEntityTypeConfiguration<PaymentCharge>
{
    public void Configure(EntityTypeBuilder<PaymentCharge> b)
    {
        b.ToTable("payment_charges");
        b.HasKey(c => c.Id);

        b.Property(c => c.Provider).HasConversion<string>().HasMaxLength(12).IsRequired();
        b.Property(c => c.Status).HasConversion<string>().HasMaxLength(12).IsRequired();

        b.Property(c => c.Amount).HasPrecision(12, 2);

        b.Property(c => c.Method).HasConversion<string>().HasMaxLength(12);
        b.Property(c => c.NetAmount).HasPrecision(12, 2);
        b.Property(c => c.ProviderChargeId).HasMaxLength(120);
        b.Property(c => c.ProviderStatus).HasMaxLength(60);
        b.Property(c => c.TxId).HasMaxLength(40);
        // BR Code de PIX dinâmico passa dos 200 caracteres com folga; o QR em PNG base64 do Asaas
        // chega a alguns KB. Sem teto: cortar qualquer um dos dois entrega um código que não paga.
        b.Property(c => c.CopyPaste);
        b.Property(c => c.QrImageBase64);
        // URL de checkout do provedor: sem teto porque o Stripe assina a dele e ela passa de 200 chars.
        b.Property(c => c.CheckoutUrl);

        // A tela financeira da OS pergunta sempre "tem cobrança aberta nesta OS?".
        b.HasIndex(c => new { c.TenantId, c.ServiceOrderId, c.Status });

        // O webhook chega com o id do provedor e nada mais: é por aqui que ele acha a cobrança.
        b.HasIndex(c => new { c.TenantId, c.ProviderChargeId });

        // Conciliação manual pelo extrato.
        b.HasIndex(c => new { c.TenantId, c.TxId });
    }
}
