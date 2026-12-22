using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class AppUserConfiguration : IEntityTypeConfiguration<AppUser>
{
    public void Configure(EntityTypeBuilder<AppUser> b)
    {
        b.ToTable("app_users");
        b.HasKey(u => u.Id);

        b.Property(u => u.Name).HasMaxLength(120).IsRequired();
        b.Property(u => u.Email).HasMaxLength(160).IsRequired();
        b.Property(u => u.PasswordHash).HasMaxLength(500);
        b.Property(u => u.Role).HasConversion<string>().HasMaxLength(30).IsRequired();
        b.Property(u => u.Phone).HasMaxLength(13);
        b.Property(u => u.AvatarUrl).HasMaxLength(500);
        b.Property(u => u.DefaultCommissionPercent).HasPrecision(5, 2);
        b.Property(u => u.SalarioMensal).HasPrecision(12, 2);
        b.Property(u => u.CalendarColor).HasMaxLength(7);
        b.Property(u => u.InviteTokenHash).HasMaxLength(64);
        b.Property(u => u.PasswordResetTokenHash).HasMaxLength(64);
        b.Property(u => u.PreferencesJson).ComoJsonb();

        b.HasIndex(u => new { u.TenantId, u.Email }).IsUnique();
        b.HasIndex(u => u.InviteTokenHash);
        b.HasIndex(u => u.PasswordResetTokenHash);

        b.HasOne(u => u.Branch)
            .WithMany()
            .HasForeignKey(u => u.BranchId)
            .OnDelete(DeleteBehavior.SetNull);

        b.Ignore(u => u.ConvitePendente);
    }
}
