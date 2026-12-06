using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class IntegrationSettingConfiguration : IEntityTypeConfiguration<IntegrationSetting>
{
    public void Configure(EntityTypeBuilder<IntegrationSetting> b)
    {
        b.ToTable("integration_settings");
        b.HasKey(s => s.Id);

        // Uma linha por provider por oficina (DOMINIO §2.15).
        b.HasIndex(s => new { s.TenantId, s.Provider }).IsUnique();

        b.Property(s => s.Provider).HasMaxLength(20).IsRequired();
        b.Property(s => s.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(s => s.StatusDetail).HasMaxLength(300);
        b.Property(s => s.PairedNumber).HasMaxLength(13);
        b.Property(s => s.ConfigJson).ComoJsonb().IsRequired();
        b.Property(s => s.SecretHints).ComoJsonb();
        // Texto cru: o conteúdo já é um blob cifrado, não um JSON consultável.
        b.Property(s => s.SecretsEncrypted);
    }
}
