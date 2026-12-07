using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data;

/// <summary>DbSet do módulo lembretes (PLANO §3.12). Partial: o <c>AppDbContext.cs</c> é da fundação.</summary>
public partial class AppDbContext
{
    public DbSet<Reminder> Reminders => Set<Reminder>();
}
