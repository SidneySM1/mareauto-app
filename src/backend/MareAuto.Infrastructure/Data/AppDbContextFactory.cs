using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MareAuto.Infrastructure.Data;

/// <summary>
/// Fábrica de design-time para <c>dotnet ef migrations add … --project MareAuto.Infrastructure
/// --startup-project MareAuto.Host --output-dir Data/Migrations</c> (CONTEXTO §4.5). A connection
/// string é descartável: gerar migration não abre conexão. Histórico em <c>auto.__EFMigrationsHistory</c>.
/// </summary>
public sealed class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var opt = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Port=5434;Database=mare_auto_design;Username=mare;Password=mare",
                n => n.MigrationsHistoryTable("__EFMigrationsHistory", "auto"))
            .Options;
        return new AppDbContext(opt);
    }
}
