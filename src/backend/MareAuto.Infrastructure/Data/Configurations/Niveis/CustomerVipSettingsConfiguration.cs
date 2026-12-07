using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations.Niveis;

/// <summary>
/// <c>customer_vip_settings</c> — a marca Cliente+, uma linha por oficina (NIVEIS §2.2).
///
/// Mesmo tratamento de <c>public_booking_settings</c>: o serviço faz "pega-ou-cria" e o índice único
/// em <c>tenant_id</c> garante que dois arranques simultâneos não deixem duas configurações da mesma
/// marca no banco — o que daria duas respostas para "qual é a condição de Cliente+".
/// </summary>
public sealed class CustomerVipSettingsConfiguration : IEntityTypeConfiguration<CustomerVipSettings>
{
    public void Configure(EntityTypeBuilder<CustomerVipSettings> b)
    {
        b.ToTable("customer_vip_settings");
        b.HasKey(x => x.Id);

        b.Property(x => x.Name).HasMaxLength(CustomerVipSettings.TamanhoNome).IsRequired();
        b.Property(x => x.Color).HasMaxLength(CustomerVipSettings.TamanhoCor).IsRequired();

        b.Property(x => x.RulesJson).ComoJsonb().IsRequired();
        b.Property(x => x.BenefitsJson).ComoJsonb().IsRequired();

        b.HasIndex(x => x.TenantId).IsUnique();
    }
}
