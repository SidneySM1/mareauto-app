using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary>
/// <c>quote_items</c> (DOMINIO §2.7). Os nomes de coluna saem do <c>SnakeCase</c> do
/// <see cref="AppDbContext"/> e são CONTRATO: o módulo <c>os</c> lê esta tabela por SQL cru
/// (<c>OsBridge</c>) para julgar T11/T15/T23/T26 — <c>approval_status</c>, <c>execution_status</c>,
/// <c>safety_rejection_confirmed</c>, <c>skip_reason</c>, <c>sort_order</c>, <c>round</c>,
/// <c>warranty_days</c>, <c>warranty_km</c> e <c>maintenance_type_id</c> precisam existir com
/// exatamente esses nomes.
///
/// NÃO há navegação para <c>Attachment</c> de propósito: o anexo é polimórfico e pertence ao módulo
/// <c>os</c>, que já configura as relações dele. A foto do item é lida por <c>QuoteItemId</c>
/// (índice já criado em <c>AttachmentConfiguration</c>) — declarar uma segunda relação aqui seria
/// mexer no modelo de outro dono.
/// </summary>
public sealed class QuoteItemConfiguration : IEntityTypeConfiguration<QuoteItem>
{
    public void Configure(EntityTypeBuilder<QuoteItem> b)
    {
        b.ToTable("quote_items");
        b.HasKey(i => i.Id);
        b.ComXmin();

        b.Property(i => i.Type).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(i => i.Source).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(i => i.Urgency).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(i => i.ApprovalStatus).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(i => i.ExecutionStatus).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(i => i.PartSourcing).HasConversion<string>().HasMaxLength(20);
        b.Property(i => i.BlockReason).HasConversion<string>().HasMaxLength(20);

        b.Property(i => i.Description).HasMaxLength(200).IsRequired();
        b.Property(i => i.Explanation).HasMaxLength(300);
        b.Property(i => i.SkipReason).HasMaxLength(200);

        b.Property(i => i.Quantity).HasPrecision(10, 3);
        foreach (var dinheiro in new[]
                 {
                     nameof(QuoteItem.UnitPrice), nameof(QuoteItem.Discount), nameof(QuoteItem.Total),
                 })
            b.Property<decimal>(dinheiro).HasPrecision(12, 2);
        b.Property(i => i.CostPrice).HasPrecision(12, 2);

        b.HasIndex(i => new { i.TenantId, i.QuoteId });

        // Fila do Radar: itens recusados/adiados por urgência viram sinal (DOMINIO §5).
        b.HasIndex(i => new { i.TenantId, i.ApprovalStatus, i.Urgency });

        // Pátio e execução: o que está aprovado e ainda não terminou.
        b.HasIndex(i => new { i.TenantId, i.ExecutionStatus });

        b.Ignore(i => i.ContaNoAprovado);
        b.Ignore(i => i.EhDesconto);
    }
}
