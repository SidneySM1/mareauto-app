using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary><c>contact_attempts</c> (DOMINIO §2.6).</summary>
public sealed class ContactAttemptConfiguration : IEntityTypeConfiguration<ContactAttempt>
{
    public void Configure(EntityTypeBuilder<ContactAttempt> b)
    {
        b.ToTable("contact_attempts");
        b.HasKey(c => c.Id);

        b.Property(c => c.Channel).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(c => c.Result).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(c => c.Note).HasMaxLength(300);
        b.Property(c => c.ActorName).HasMaxLength(120);

        b.HasIndex(c => new { c.TenantId, c.ServiceOrderId });
        // O job de "sem retorno" varre por próxima tentativa.
        b.HasIndex(c => new { c.TenantId, c.NextAttemptAt });
    }
}
