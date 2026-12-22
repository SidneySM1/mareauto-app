using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary>
/// <c>payable_schedules</c> (FIN-05) — as contas fixas.
///
/// <para>
/// A chave estrangeira para <c>expense_categories</c> existe porque é vínculo DENTRO do módulo;
/// para fora (<c>SupplierId</c>, <c>CreatedById</c>) continua Guid solto, como manda PLANO §3.
/// <c>Restrict</c> e não <c>Cascade</c>: aqui nada se apaga — encerra-se —, então cascata só
/// serviria para um DELETE acidental levar junto o que não devia.
/// </para>
/// </summary>
public sealed class PayableScheduleConfiguration : IEntityTypeConfiguration<PayableSchedule>
{
    public void Configure(EntityTypeBuilder<PayableSchedule> b)
    {
        b.ToTable("payable_schedules");
        b.HasKey(s => s.Id);

        b.Property(s => s.Description).HasMaxLength(160).IsRequired();
        b.Property(s => s.PayeeName).HasMaxLength(120);
        b.Property(s => s.Amount).HasPrecision(12, 2);
        b.Property(s => s.Frequency).HasConversion<string>().HasMaxLength(16).IsRequired();
        b.Property(s => s.WeekendRule).HasConversion<string>().HasMaxLength(24).IsRequired();
        b.Property(s => s.Status).HasConversion<string>().HasMaxLength(12).IsRequired();
        b.Property(s => s.PauseReason).HasMaxLength(200);

        b.HasOne<ExpenseCategory>()
            .WithMany()
            .HasForeignKey(s => s.ExpenseCategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        b.Property(s => s.SourceKey).HasMaxLength(120);

        // A fila do PayableDueJob: regras ativas com data para gerar.
        b.HasIndex(s => new { s.TenantId, s.Status, s.NextDueDate });

        // Idempotência das regras que nascem de um fato do sistema (hoje: o salário).
        //
        // O filtro EXCLUI as encerradas, e isso não é detalhe: quem sai da oficina e volta precisa
        // poder ter salário de novo. Um único sobre a chave inteira guardaria a regra morta para
        // sempre e o botão daria erro de banco, sem explicação possível na tela.
        b.HasIndex(s => new { s.TenantId, s.SourceKey })
            .IsUnique()
            .HasFilter("source_key IS NOT NULL AND status <> 'Ended'")
            .HasDatabaseName("ux_payable_schedules_tenant_source_viva");

        b.ComXmin();
    }
}
