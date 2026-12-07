using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations.Niveis;

/// <summary>
/// <c>customer_tiers</c> — os degraus da escada do cliente (NIVEIS §1.1).
///
/// Sem FK nenhuma para fora: o integrador acrescenta as que fizerem sentido na migration única
/// (PLANO §3). <see cref="CustomerTier.RulesJson"/> e <see cref="CustomerTier.BenefitsJson"/> são
/// <c>jsonb</c> no PostgreSQL e texto no SQLite dos testes, via <c>ComoJsonb()</c>.
///
/// O índice <c>(tenant_id, order)</c> é ÚNICO: duas linhas na mesma ordem fariam a escada virar
/// empate, e o cálculo escolheria "o maior" de um jeito que depende da ordem de leitura do banco.
/// </summary>
public sealed class CustomerTierConfiguration : IEntityTypeConfiguration<CustomerTier>
{
    public void Configure(EntityTypeBuilder<CustomerTier> b)
    {
        b.ToTable("customer_tiers");
        b.HasKey(x => x.Id);

        b.Property(x => x.Name).HasMaxLength(CustomerTier.TamanhoNome).IsRequired();
        b.Property(x => x.Color).HasMaxLength(CustomerTier.TamanhoCor).IsRequired();

        b.Property(x => x.RulesJson).ComoJsonb().IsRequired();
        b.Property(x => x.BenefitsJson).ComoJsonb().IsRequired();

        // A escada inteira é lida junta, sempre em ordem: é o degrau mais alto que bate que vence.
        b.HasIndex(x => new { x.TenantId, x.Order }).IsUnique();
    }
}
