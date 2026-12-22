using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary>
/// <c>expense_categories</c> (FIN-05). Catálogo por oficina, no molde de <c>maintenance_types</c>:
/// <c>Code</c> estável para o código referenciar, <c>Name</c> editável para a oficina renomear.
/// Sem <c>xmin</c> — é catálogo, ninguém disputa a mesma linha.
/// </summary>
public sealed class ExpenseCategoryConfiguration : IEntityTypeConfiguration<ExpenseCategory>
{
    public void Configure(EntityTypeBuilder<ExpenseCategory> b)
    {
        b.ToTable("expense_categories");
        b.HasKey(c => c.Id);

        b.Property(c => c.Code).HasMaxLength(30).IsRequired();
        b.Property(c => c.Name).HasMaxLength(60).IsRequired();
        b.Property(c => c.Kind).HasConversion<string>().HasMaxLength(12).IsRequired();

        // O seed compara por Code: é isto que o torna idempotente sem sobrescrever nome renomeado.
        b.HasIndex(c => new { c.TenantId, c.Code })
            .IsUnique()
            .HasDatabaseName("ux_expense_categories_tenant_code");

        // A ordem do Select da tela.
        b.HasIndex(c => new { c.TenantId, c.IsActive, c.SortOrder });
    }
}
