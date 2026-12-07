using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary>
/// <c>receivables</c> (DOMINIO §2.17). Sem FK nenhuma (PLANO §3): OS, cliente e autorizador são Guid
/// solto de outros módulos.
/// </summary>
public sealed class ReceivableConfiguration : IEntityTypeConfiguration<Receivable>
{
    public void Configure(EntityTypeBuilder<Receivable> b)
    {
        b.ToTable("receivables");
        b.HasKey(r => r.Id);

        b.Property(r => r.Status).HasConversion<string>().HasMaxLength(12).IsRequired();
        b.Property(r => r.Amount).HasPrecision(12, 2);
        b.Property(r => r.PaidAmount).HasPrecision(12, 2);
        b.Property(r => r.Notes).HasMaxLength(500);

        // DOMINIO §2.17 pede IX(TenantId, Status, DueDate): é o recorte do painel de inadimplência
        // (GET /receber?status=&vencidasAte=) e a fila do ReceivableOverdueJob.
        b.HasIndex(r => new { r.TenantId, r.Status, r.DueDate });

        // Parcelas de uma OS (aba Financeiro) e do cliente (ficha).
        b.HasIndex(r => new { r.TenantId, r.ServiceOrderId, r.InstallmentNumber });
        b.HasIndex(r => new { r.TenantId, r.CustomerId });

        // SEM índice único em (OS, número) de propósito. A idempotência do "pagar depois" é do
        // serviço, que devolve o acordo EM ABERTO já existente em vez de criar outro; um único no
        // banco bloquearia o caso legítimo de refazer o acordo depois de cancelá-lo (3 parcelas
        // canceladas e 2 novas usariam os números 1 e 2 de novo).

        // Edição concorrente (quitar × cobrar × cancelar) exige o rowVersion lido (API §0).
        b.ComXmin();
    }
}
