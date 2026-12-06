using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class NumberSequenceConfiguration : IEntityTypeConfiguration<NumberSequence>
{
    public void Configure(EntityTypeBuilder<NumberSequence> b)
    {
        b.ToTable("number_sequences");
        b.HasKey(s => s.Id);

        b.Property(s => s.Key).HasMaxLength(20).IsRequired();
        b.Property(s => s.NextValue).IsRequired();

        b.HasIndex(s => new { s.TenantId, s.Key }).IsUnique();
    }
}
