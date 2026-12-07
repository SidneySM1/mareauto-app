using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data;

/// <summary>
/// DbSets do módulo <c>orcamento</c> (PLANO §3.7). Partial: o <c>AppDbContext.cs</c> da fundação não
/// é tocado. As tabelas <c>quotes</c> e <c>quote_items</c> também são lidas por SQL cru pelo módulo
/// <c>os</c> (<c>OsBridge</c>) enquanto a árvore não está integrada — a existência destes DbSets não
/// muda aquele contrato, só dá LINQ a quem é o dono.
/// </summary>
public partial class AppDbContext
{
    public DbSet<Quote> Quotes => Set<Quote>();
    public DbSet<QuoteItem> QuoteItems => Set<QuoteItem>();
}
