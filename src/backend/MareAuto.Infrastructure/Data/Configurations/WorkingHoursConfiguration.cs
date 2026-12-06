using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

public sealed class WorkingHoursConfiguration : IEntityTypeConfiguration<WorkingHours>
{
    public void Configure(EntityTypeBuilder<WorkingHours> b)
    {
        b.ToTable("working_hours");
        b.HasKey(x => x.Id);

        // UX(TenantId, BranchId, DayOfWeek) — DOMINIO §2.9: um registro por dia da semana.
        b.HasIndex(x => new { x.TenantId, x.BranchId, x.DayOfWeek }).IsUnique();
    }
}
