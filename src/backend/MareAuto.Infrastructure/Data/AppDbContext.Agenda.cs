using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data;

/// <summary>
/// DbSets do módulo agenda (PLANO §3.9). Todas são <c>TenantEntity</c>, então entram no filtro
/// global. O arquivo principal <c>AppDbContext.cs</c> não é tocado por módulo nenhum.
/// </summary>
public partial class AppDbContext
{
    public DbSet<Bay> Bays => Set<Bay>();
    public DbSet<WorkingHours> WorkingHours => Set<WorkingHours>();
    public DbSet<ScheduleBlock> ScheduleBlocks => Set<ScheduleBlock>();
    public DbSet<Appointment> Appointments => Set<Appointment>();

    /// <summary>Configuração do link público de agendamento (AGE-06): uma linha por oficina.</summary>
    public DbSet<PublicBookingSettings> PublicBookingSettings => Set<PublicBookingSettings>();
}
