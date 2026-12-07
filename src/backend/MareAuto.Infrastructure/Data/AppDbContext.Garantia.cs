using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data;

/// <summary>DbSet do módulo garantia (PLANO §3.11). Partial: o <c>AppDbContext.cs</c> é da fundação.</summary>
public partial class AppDbContext
{
    public DbSet<ServiceWarranty> ServiceWarranties => Set<ServiceWarranty>();
}
