using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary>
/// <c>payables</c> (FIN-05). O espelho de <c>receivables</c>, inclusive no índice principal.
///
/// <para>
/// DOIS ÍNDICES ÚNICOS FILTRADOS carregam sozinhos as garantias do módulo, e por isso têm nome:
/// <c>ux_payables_tenant_source</c> impede a mesma conta automática nascer duas vezes (conferir o
/// mesmo pedido de compra em duas abas), e <c>ux_payables_tenant_schedule_occurrence</c> impede a
/// conta fixa gerar a mesma ocorrência duas vezes.
/// </para>
///
/// <para>
/// O segundo é a ÚNICA garantia real contra duplicata do motor: o agendador guarda a última
/// execução em memória, então reiniciar a API roda o job de novo na hora. Por isso nenhum caminho
/// pode inserir ocorrência fora de <c>GerarOcorrenciasAsync</c>.
/// </para>
/// </summary>
public sealed class PayableConfiguration : IEntityTypeConfiguration<Payable>
{
    public void Configure(EntityTypeBuilder<Payable> b)
    {
        b.ToTable("payables");
        b.HasKey(p => p.Id);

        b.Property(p => p.Description).HasMaxLength(160).IsRequired();
        b.Property(p => p.PayeeName).HasMaxLength(120);
        b.Property(p => p.Competence).HasMaxLength(7);
        b.Property(p => p.Amount).HasPrecision(12, 2);
        b.Property(p => p.PaidAmount).HasPrecision(12, 2);
        b.Property(p => p.Status).HasConversion<string>().HasMaxLength(12).IsRequired();
        b.Property(p => p.Origin).HasConversion<string>().HasMaxLength(16).IsRequired();
        b.Property(p => p.SourceKey).HasMaxLength(120);
        b.Property(p => p.DocumentFileKey).HasMaxLength(400);
        b.Property(p => p.BarcodeLine).HasMaxLength(60);
        b.Property(p => p.Notes).HasMaxLength(500);

        b.HasOne<ExpenseCategory>()
            .WithMany()
            .HasForeignKey(p => p.ExpenseCategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<PayableSchedule>()
            .WithMany()
            .HasForeignKey(p => p.PayableScheduleId)
            .OnDelete(DeleteBehavior.Restrict);

        // O recorte do painel (GET /a-pagar) e a fila do job. Espelho literal do de receivables.
        b.HasIndex(p => new { p.TenantId, p.Status, p.DueDate });

        b.HasIndex(p => new { p.TenantId, p.SupplierId });

        // Despesa por categoria no período (relatório financeiro).
        b.HasIndex(p => new { p.TenantId, p.ExpenseCategoryId, p.DueDate });

        b.HasIndex(p => new { p.TenantId, p.Number })
            .IsUnique()
            .HasDatabaseName("ux_payables_tenant_number");

        // Idempotência das automáticas.
        b.HasIndex(p => new { p.TenantId, p.SourceKey })
            .IsUnique()
            .HasFilter("source_key IS NOT NULL")
            .HasDatabaseName("ux_payables_tenant_source");

        // Antiduplicação do motor de recorrência.
        b.HasIndex(p => new { p.TenantId, p.PayableScheduleId, p.OccurrenceNumber })
            .IsUnique()
            .HasFilter("payable_schedule_id IS NOT NULL")
            .HasDatabaseName("ux_payables_tenant_schedule_occurrence");

        b.ComXmin();
    }
}
