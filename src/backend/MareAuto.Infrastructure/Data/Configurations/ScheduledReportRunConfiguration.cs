using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary>
/// <c>scheduled_report_runs</c> (DOMINIO §2.19). Sem FK nenhuma: a entidade de origem é o próprio
/// tenant, e o resumo não aponta para OS, cliente nem usuário.
/// </summary>
public sealed class ScheduledReportRunConfiguration : IEntityTypeConfiguration<ScheduledReportRun>
{
    public void Configure(EntityTypeBuilder<ScheduledReportRun> b)
    {
        b.ToTable("scheduled_report_runs");
        b.HasKey(r => r.Id);

        b.Property(r => r.ReportKey).HasMaxLength(ScheduledReportRun.TamanhoDaChave).IsRequired();
        b.Property(r => r.Destination).HasMaxLength(ScheduledReportRun.TamanhoDoDestino).IsRequired();
        b.Property(r => r.SummaryJson).ComoJsonb().IsRequired();

        // A LINHA QUE EVITA O RESUMO DUPLICADO (DOMINIO §2.19). Dois processos da API, dois ticks
        // simultâneos ou um reinício às 19:05 trazem a mesma tripla, e o segundo INSERT falha em vez
        // de virar uma segunda mensagem no grupo da oficina. Índice único COMUM, sem HasFilter, que
        // é o que o SQLite dos testes aceita.
        b.HasIndex(r => new { r.TenantId, r.ReportKey, r.RunDate }).IsUnique();

        // Histórico da tela /relatorios/resumos (P2): mais recente primeiro.
        b.HasIndex(r => new { r.TenantId, r.SentAt });
    }
}
