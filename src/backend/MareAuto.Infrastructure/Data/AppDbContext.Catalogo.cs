using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data;

/// <summary>DbSets do módulo <c>catalogo</c> (PLANO §3.5). O <c>AppDbContext.cs</c> não é tocado.</summary>
public partial class AppDbContext
{
    public DbSet<ServiceCatalogItem> ServiceCatalogItems => Set<ServiceCatalogItem>();
    public DbSet<Part> Parts => Set<Part>();
    public DbSet<Kit> Kits => Set<Kit>();
    public DbSet<KitItem> KitItems => Set<KitItem>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
}
