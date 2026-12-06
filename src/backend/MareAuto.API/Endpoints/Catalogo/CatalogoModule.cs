using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Catalog;

namespace MareAuto.API.Endpoints.Catalogo;

/// <summary>
/// Registro de DI do módulo <c>catalogo</c> (PLANO §3). O integrador chama
/// <c>builder.Services.AddCatalogo();</c> em <c>Program.cs</c>. As rotas se mapeiam sozinhas
/// (<c>MapearModulos</c> varre os <see cref="IEndpointModule"/>), então este método existe para os
/// serviços e para os HOOKS DE SEED: o catálogo padrão precisa nascer em toda oficina nova (PLANO §4.1).
/// </summary>
public static class CatalogoModule
{
    private static bool _seedRegistrado;

    public static IServiceCollection AddCatalogo(this IServiceCollection services)
    {
        services.AddScoped<ICatalogSearchService, CatalogSearchService>();
        services.AddScoped<PriceAdjustService>();
        services.AddScoped<SupplierService>();

        // Idempotente: AddCatalogo chamado duas vezes (testes, host recarregado) não duplica o hook.
        if (!_seedRegistrado)
        {
            SeedData.PorTenant.Add(SeedData.SeedCatalogoAsync);
            SeedData.Demo.Add(SeedData.SeedCatalogoDemoAsync);
            _seedRegistrado = true;
        }

        return services;
    }
}
