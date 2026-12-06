using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class NotificationRuleConfiguration : IEntityTypeConfiguration<NotificationRule>
{
    public void Configure(EntityTypeBuilder<NotificationRule> b)
    {
        b.ToTable("notification_rules");
        b.HasKey(r => r.Id);

        b.Property(r => r.EventKey).HasMaxLength(60).IsRequired();
        b.Property(r => r.GroupJid).HasMaxLength(60);
        b.Property(r => r.WindowKind).HasConversion<string>().HasMaxLength(20);
        b.Property(r => r.Severity).HasConversion<string>().HasMaxLength(20);

        // text[] no PostgreSQL; o AppDbContext converte para JSON nos testes em SQLite.
        b.Property(r => r.Channels).IsRequired();
        b.Property(r => r.Roles).IsRequired();

        b.HasIndex(r => new { r.TenantId, r.EventKey }).IsUnique();
    }
}
