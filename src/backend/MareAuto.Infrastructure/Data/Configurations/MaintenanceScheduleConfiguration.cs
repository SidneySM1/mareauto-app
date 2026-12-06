using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations;

/// <summary>
/// Tabela GLOBAL de intervalos por modelo: <c>MaintenanceSchedule</c> herda <c>BaseEntity</c>, então
/// o <c>AppDbContext</c> não lhe aplica o filtro de tenant (DOMINIO §1) e o único índice é por
/// marca/família/faixa de ano — sem <c>TenantId</c>, de propósito.
/// </summary>
public sealed class MaintenanceScheduleConfiguration : IEntityTypeConfiguration<MaintenanceSchedule>
{
    public void Configure(EntityTypeBuilder<MaintenanceSchedule> b)
    {
        b.ToTable("maintenance_schedules");
        b.HasKey(s => s.Id);

        b.Property(s => s.Brand).HasMaxLength(60).IsRequired();
        b.Property(s => s.ModelFamily).HasMaxLength(40).IsRequired();
        b.Property(s => s.Source).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(s => s.ItemsJson).ComoJsonb().IsRequired();

        b.HasIndex(s => new { s.Brand, s.ModelFamily, s.YearFrom, s.YearTo }).IsUnique();
    }
}
