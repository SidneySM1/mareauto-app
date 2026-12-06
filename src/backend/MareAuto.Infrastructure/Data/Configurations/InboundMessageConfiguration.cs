using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class InboundMessageConfiguration : IEntityTypeConfiguration<InboundMessage>
{
    public void Configure(EntityTypeBuilder<InboundMessage> b)
    {
        b.ToTable("inbound_messages");
        b.HasKey(m => m.Id);

        b.Property(m => m.FromNumber).HasMaxLength(20).IsRequired();
        b.Property(m => m.Interpretation).HasMaxLength(20);
        b.Property(m => m.RawJson).ComoJsonb().IsRequired();

        b.HasIndex(m => new { m.TenantId, m.FromNumber, m.ReceivedAt }).IsDescending(false, false, true);
    }
}
