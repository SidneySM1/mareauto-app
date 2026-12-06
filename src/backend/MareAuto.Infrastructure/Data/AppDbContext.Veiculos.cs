using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data;

/// <summary>
/// DbSets do módulo <c>veiculos</c> (PLANO §3.4). <see cref="VehicleModelImages"/> é cache GLOBAL
/// (sem tenant, fora do filtro) — DOMINIO §1.
/// </summary>
public partial class AppDbContext
{
    public DbSet<Vehicle> Vehicles => Set<Vehicle>();
    public DbSet<VehicleMileageLog> VehicleMileageLogs => Set<VehicleMileageLog>();
    public DbSet<VehicleModelImage> VehicleModelImages => Set<VehicleModelImage>();
    public DbSet<VehicleLookupCache> VehicleLookupCache => Set<VehicleLookupCache>();
}
