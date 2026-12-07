using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class ChecklistResultConfiguration : IEntityTypeConfiguration<ChecklistResult>
{
    public void Configure(EntityTypeBuilder<ChecklistResult> b)
    {
        b.ToTable("checklist_results");
        b.HasKey(x => x.Id);

        b.Property(x => x.State).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.Note).HasMaxLength(300);

        // UX(TenantId, ServiceOrderId, ChecklistItemId) de DOMINIO §2.8: responder de novo é UPSERT.
        b.HasIndex(x => new { x.TenantId, x.ServiceOrderId, x.ChecklistItemId }).IsUnique();

        // IX(TenantId, State): o Radar procura achados (Attention/Replace) por oficina.
        b.HasIndex(x => new { x.TenantId, x.State });
        b.HasIndex(x => new { x.TenantId, x.ServiceOrderId, x.ChecklistTemplateId });
    }
}
