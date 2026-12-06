using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data;

/// <summary>DbSets do módulo `clientes` (PLANO §3.3). O <c>AppDbContext.cs</c> não é editado por módulo.</summary>
public partial class AppDbContext
{
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<CustomerContact> CustomerContacts => Set<CustomerContact>();
    public DbSet<CustomerConsent> CustomerConsents => Set<CustomerConsent>();
}
