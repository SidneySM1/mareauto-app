using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data;

/// <summary>DbSets do módulo financeiro (PLANO §3.17). Partial: o <c>AppDbContext.cs</c> é da fundação.</summary>
public partial class AppDbContext
{
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentCharge> PaymentCharges => Set<PaymentCharge>();
    public DbSet<Receivable> Receivables => Set<Receivable>();
    public DbSet<Commission> Commissions => Set<Commission>();
}
