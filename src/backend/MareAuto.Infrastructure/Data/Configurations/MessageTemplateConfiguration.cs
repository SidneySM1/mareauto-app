using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class MessageTemplateConfiguration : IEntityTypeConfiguration<MessageTemplate>
{
    public void Configure(EntityTypeBuilder<MessageTemplate> b)
    {
        b.ToTable("message_templates");
        b.HasKey(t => t.Id);

        b.Property(t => t.EventKey).HasMaxLength(60).IsRequired();
        b.Property(t => t.Channel).HasConversion<string>().HasMaxLength(20);
        b.Property(t => t.Audience).HasConversion<string>().HasMaxLength(20);
        b.Property(t => t.Subject).HasMaxLength(160);
        b.Property(t => t.Body).IsRequired();

        b.HasIndex(t => new { t.TenantId, t.EventKey, t.Channel, t.Audience }).IsUnique();
    }
}
