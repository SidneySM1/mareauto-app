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

    // ── O outro lado do caixa (FIN-05) ──────────────────────────────────────────────────────
    public DbSet<ExpenseCategory> ExpenseCategories => Set<ExpenseCategory>();
    public DbSet<PayableSchedule> PayableSchedules => Set<PayableSchedule>();
    public DbSet<Payable> Payables => Set<Payable>();
    public DbSet<PayablePayment> PayablePayments => Set<PayablePayment>();
}
