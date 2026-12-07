using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class ChecklistItemConfiguration : IEntityTypeConfiguration<ChecklistItem>
{
    public void Configure(EntityTypeBuilder<ChecklistItem> b)
    {
        b.ToTable("checklist_items");
        b.HasKey(x => x.Id);

        b.Property(x => x.Label).HasMaxLength(120).IsRequired();
        b.Property(x => x.Group).HasMaxLength(60);
        b.Property(x => x.TirePosition).HasMaxLength(10);

        b.HasIndex(x => new { x.TenantId, x.TemplateId, x.SortOrder });
        b.HasIndex(x => new { x.TenantId, x.MaintenanceTypeId });
    }
}
