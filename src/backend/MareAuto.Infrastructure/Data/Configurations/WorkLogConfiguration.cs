using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class WorkLogConfiguration : IEntityTypeConfiguration<WorkLog>
{
    public void Configure(EntityTypeBuilder<WorkLog> b)
    {
        b.ToTable("work_logs");
        b.HasKey(x => x.Id);

        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.Source).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.PauseReason).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Notes).HasMaxLength(500);

        // "Um aberto por usuário" (RN-21) é UX(TenantId, UserId) WHERE ended_at IS NULL em DOMINIO §2.8.
        // O índice PARCIAL não vai aqui: o SQLite dos testes não tem HasFilter, e um único global
        // impediria o mecânico de ter mais de um apontamento FECHADO — ou seja, qualquer segundo
        // serviço do dia. A regra é garantida pelo WorkLogService (fecha o anterior com OtherJob) e o
        // índice parcial entra na migration à mão (ver notas do integrador).
        b.HasIndex(x => new { x.TenantId, x.UserId, x.EndedAt });

        // "Quanto tempo esta OS levou?" e "quanto tempo este item levou?" (relatório de produtividade).
        b.HasIndex(x => new { x.TenantId, x.ServiceOrderId });
        b.HasIndex(x => new { x.TenantId, x.QuoteItemId });
    }
}
