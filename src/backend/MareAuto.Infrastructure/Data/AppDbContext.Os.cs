using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data;

/// <summary>
/// DbSets do módulo <c>os</c> (PLANO §3.6). Partial: o <c>AppDbContext.cs</c> da fundação não é tocado.
/// <c>Attachment</c> é polimórfico e serve a todos os módulos (foto de peça, print de aprovação,
/// nota fiscal), mas o dono do DbSet é este módulo.
/// </summary>
public partial class AppDbContext
{
    public DbSet<ServiceOrder> ServiceOrders => Set<ServiceOrder>();
    public DbSet<ServiceOrderStatusHistory> ServiceOrderStatusHistory => Set<ServiceOrderStatusHistory>();
    public DbSet<ServiceOrderNote> ServiceOrderNotes => Set<ServiceOrderNote>();
    public DbSet<CheckInInspection> CheckInInspections => Set<CheckInInspection>();
    public DbSet<VehicleDamage> VehicleDamages => Set<VehicleDamage>();
    public DbSet<Attachment> Attachments => Set<Attachment>();
    public DbSet<AcceptanceRecord> AcceptanceRecords => Set<AcceptanceRecord>();
    public DbSet<ContactAttempt> ContactAttempts => Set<ContactAttempt>();
}
