using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary>
/// <c>radar_suggestions</c> (DOMINIO §2.13). Sem FK nenhuma: veículo, cliente, serviços sugeridos,
/// OS e mensagem do outbox são Guid solto de outros módulos (PLANO §3) — o integrador acrescenta as
/// FKs na migration única.
///
/// <b>O índice que falta aqui de propósito.</b> DOMINIO §2.13 pede
/// <c>UX(TenantId, VehicleId) WHERE Status IN ('Queued','Snoozed')</c> — uma sugestão ATIVA por
/// veículo, garantida pelo banco. É índice PARCIAL, que o SQLite dos testes não aceita
/// (<c>HasFilter</c> vira SQL inválido lá), então ele fica FORA desta configuração e entra na
/// migration escrita pelo integrador (está no relatório). Enquanto isso a garantia é de código: a
/// geração aplica a exclusão 4 de DOMINIO §5.1 e o Match revalida antes de criar a OS.
///
/// Os dois <c>Guid[]</c> usam <c>PrimitiveCollection</c>, igual ao <c>Appointment</c>: <c>uuid[]</c>
/// no PostgreSQL e JSON no SQLite dos testes, sem conversor escrito à mão. "Pular é por usuário" é
/// recortado em MEMÓRIA sobre a fila do dia (dezenas de linhas), e não em SQL, para a consulta não
/// depender de operador de array de um provedor só.
/// </summary>
public sealed class RadarSuggestionConfiguration : IEntityTypeConfiguration<RadarSuggestion>
{
    public void Configure(EntityTypeBuilder<RadarSuggestion> b)
    {
        b.ToTable("radar_suggestions");
        b.HasKey(r => r.Id);

        b.Property(r => r.Priority).HasConversion<string>().HasMaxLength(10).IsRequired();
        b.Property(r => r.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        b.Property(r => r.NotApplicableReason).HasConversion<string>().HasMaxLength(20);

        b.Property(r => r.Headline).HasMaxLength(RadarSuggestion.TamanhoHeadline).IsRequired();
        b.Property(r => r.Body).IsRequired();
        b.Property(r => r.MessagePreview).IsRequired();
        b.Property(r => r.FinalMessage).HasMaxLength(RadarSuggestion.TamanhoMensagemFinal);
        b.Property(r => r.NotApplicableNote).HasMaxLength(500);
        b.Property(r => r.AiModel).HasMaxLength(40);

        // Evidência de cada sinal (o chip do cartão abre a origem).
        b.Property(r => r.SignalsJson).ComoJsonb().IsRequired();

        b.PrimitiveCollection(r => r.SuggestedServiceIds);
        b.PrimitiveCollection(r => r.SkippedByUserIds);

        // Fila do deck: Crítica primeiro, maior score primeiro (DOMINIO §5.4 e §2.13).
        b.HasIndex(r => new { r.TenantId, r.Status, r.Priority, r.Score });

        // Histórico do veículo no painel lateral e as exclusões de §5.1 (cooldown, reentrada).
        b.HasIndex(r => new { r.TenantId, r.VehicleId, r.GeneratedAt });

        // Cooldown de marketing por cliente e "um veículo por cliente no lote".
        b.HasIndex(r => new { r.TenantId, r.CustomerId, r.Status, r.DecidedAt });

        // Expiração (RadarExpirationJob) e o funil por lote (RAD-07).
        b.HasIndex(r => new { r.TenantId, r.Status, r.ExpiresAt });
        b.HasIndex(r => new { r.TenantId, r.BatchId });

        // "Esta OS veio do Radar?" — leitura do RadarNoReplyJob e do funil.
        b.HasIndex(r => new { r.TenantId, r.ServiceOrderId });
    }
}
