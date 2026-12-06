using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class UserNotificationPreferenceConfiguration : IEntityTypeConfiguration<UserNotificationPreference>
{
    public void Configure(EntityTypeBuilder<UserNotificationPreference> b)
    {
        b.ToTable("user_notification_preferences");
        b.HasKey(p => p.Id);

        b.Property(p => p.EventKey).HasMaxLength(60).IsRequired();

        b.HasIndex(p => new { p.TenantId, p.UserId, p.EventKey }).IsUnique();
    }
}
