using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary>
/// <c>service_warranties</c> (DOMINIO §2.11). Sem FK nenhuma: OS, item do orçamento, veículo e
/// cliente são Guid solto de outros módulos (PLANO §3) — o integrador acrescenta as FKs na migration
/// única.
/// </summary>
public sealed class ServiceWarrantyConfiguration : IEntityTypeConfiguration<ServiceWarranty>
{
    public void Configure(EntityTypeBuilder<ServiceWarranty> b)
    {
        b.ToTable("service_warranties");
        b.HasKey(g => g.Id);

        b.Property(g => g.Description).HasMaxLength(200).IsRequired();
        b.Property(g => g.Status).HasConversion<string>().HasMaxLength(10).IsRequired();
        b.Property(g => g.VoidReason).HasMaxLength(120);
        b.Property(g => g.Terms).HasMaxLength(2000);

        // UMA garantia por item do orçamento. É esta linha que torna a geração em T26 idempotente:
        // a entrega pode rodar de novo (reentrega de T28, retry do WarrantyGenerationJob, dois ticks
        // ao mesmo tempo) e continua existindo uma garantia só por item.
        b.HasIndex(g => new { g.TenantId, g.QuoteItemId }).IsUnique();

        // DOMINIO §2.11: o índice da consulta por veículo (ficha do veículo, acompanhamento público,
        // validação do acionamento).
        b.HasIndex(g => new { g.TenantId, g.VehicleId, g.Status });

        // Lista de /garantias com filtro por situação e ordenação por vencimento (TELAS §3.21), e a
        // fila do job de expiração. Índice COMUM, não parcial: HasFilter não passa no SQLite dos
        // testes e o ganho aqui seria irrelevante.
        b.HasIndex(g => new { g.TenantId, g.Status, g.EndsAt });

        // Garantias geradas por uma OS (aba Garantias do detalhe) e o retorno em garantia (RN-28).
        b.HasIndex(g => new { g.TenantId, g.ServiceOrderId });
        b.HasIndex(g => new { g.TenantId, g.ClaimedInServiceOrderId });
        b.HasIndex(g => new { g.TenantId, g.CustomerId });

        // Edição concorrente de prazo/termos e anulação exigem o rowVersion lido (API §0).
        b.ComXmin();
    }
}
