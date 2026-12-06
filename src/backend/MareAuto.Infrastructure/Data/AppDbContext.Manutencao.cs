using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data;

/// <summary>
/// DbSets do módulo manutenção (PLANO §3.10). <c>MaintenanceSchedules</c> é a tabela global de
/// DOMINIO §1 (herda <c>BaseEntity</c>): consultá-la NÃO recorta por tenant — nunca guarde
/// dado de cliente nela.
/// </summary>
public partial class AppDbContext
{
    public DbSet<MaintenanceType> MaintenanceTypes => Set<MaintenanceType>();
    public DbSet<MaintenancePlan> MaintenancePlans => Set<MaintenancePlan>();
    public DbSet<MaintenanceRecord> MaintenanceRecords => Set<MaintenanceRecord>();
    public DbSet<MaintenanceSchedule> MaintenanceSchedules => Set<MaintenanceSchedule>();
}
