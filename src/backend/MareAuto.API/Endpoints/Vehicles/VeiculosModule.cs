using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Vehicles;
using MareAuto.Infrastructure.Services.Vehicles.Fipe;
using MareAuto.Infrastructure.Services.Vehicles.Images;
using MareAuto.Infrastructure.Services.Vehicles.Logos;
using MareAuto.Infrastructure.Services.Vehicles.PlateLookup;

namespace MareAuto.API.Endpoints.Vehicles;

/// <summary>
/// Registro de DI do módulo <c>veiculos</c> (PLANO §3). O integrador chama
/// <c>services.AddVeiculos()</c> em <c>Program.cs</c>; as rotas já são mapeadas sozinhas pela varredura
/// de <c>IEndpointModule</c>.
///
/// Os serviços são registrados com FÁBRICA e <c>GetService</c> (não <c>GetRequiredService</c>) para o
/// <see cref="IIntegrationSettingsReader"/> ser OPCIONAL: ele é implementado pelo módulo
/// <c>integracoes</c> e, sem ele, FIPE e imagens continuam funcionando com os padrões e a consulta de
/// placa responde "sem provedor" — exatamente o comportamento pedido em INTEGRACOES §3.
/// </summary>
public static class VeiculosModule
{
    public static IServiceCollection AddVeiculos(this IServiceCollection services)
    {
        services.AddMemoryCache();

        // HttpClients nomeados: timeouts curtos e User-Agent identificável (obrigatório na Wikimedia).
        services.AddHttpClient(FipeClient.HttpClientName, c =>
        {
            c.Timeout = TimeSpan.FromSeconds(12);
            c.DefaultRequestHeaders.UserAgent.ParseAdd(WikipediaImageProvider.UserAgentPadrao);
            c.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        });

        services.AddHttpClient(WikipediaImageProvider.HttpClientName, c =>
        {
            c.Timeout = TimeSpan.FromSeconds(8);
            c.DefaultRequestHeaders.UserAgent.ParseAdd(WikipediaImageProvider.UserAgentPadrao);
        });

        services.AddHttpClient(BrandLogoProvider.HttpClientName, c =>
        {
            c.Timeout = TimeSpan.FromSeconds(8);
            c.DefaultRequestHeaders.UserAgent.ParseAdd(WikipediaImageProvider.UserAgentPadrao);
        });

        services.AddHttpClient(ApiPlacasProvider.HttpClientName, c =>
        {
            c.Timeout = TimeSpan.FromSeconds(12);
            c.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        });

        // POR ESCOPO, E NÃO SINGLETON: a fábrica resolve IIntegrationSettingsReader (a configuração
        // da FIPE é por oficina), que é um serviço com escopo de requisição. Um singleton pedindo
        // serviço com escopo estoura só na primeira chamada, em tempo de execução — foi o 500 da
        // integração de 06/12/2026 em GET /api/vehicles/fipe/marcas. O cache da FIPE continua
        // valendo entre requisições porque vive no IMemoryCache, que é singleton.
        services.AddScoped<IFipeClient>(sp => new FipeClient(
            sp.GetRequiredService<IHttpClientFactory>(),
            sp.GetRequiredService<Microsoft.Extensions.Caching.Memory.IMemoryCache>(),
            sp.GetRequiredService<ILogger<FipeClient>>(),
            sp.GetService<IIntegrationSettingsReader>()));

        services.AddScoped<IVehicleImageProvider>(sp => new WikipediaImageProvider(
            sp.GetRequiredService<Infrastructure.Data.AppDbContext>(),
            sp.GetRequiredService<IHttpClientFactory>(),
            sp.GetRequiredService<IFileStorage>(),
            sp.GetRequiredService<ILogger<WikipediaImageProvider>>()));

        services.AddSingleton<IBrandLogoProvider>(sp => new BrandLogoProvider(
            sp.GetRequiredService<IHttpClientFactory>(),
            sp.GetRequiredService<IFileStorage>(),
            sp.GetRequiredService<ILogger<BrandLogoProvider>>()));

        // Provedores de placa: todos registrados; o serviço escolhe pelo `provedor` do tenant.
        services.AddScoped<IPlateLookupProvider>(_ => new NoneProvider());
        services.AddScoped<IPlateLookupProvider>(sp => new ApiPlacasProvider(
            sp.GetRequiredService<IHttpClientFactory>(),
            sp.GetRequiredService<ILogger<ApiPlacasProvider>>(),
            sp.GetService<IIntegrationSettingsReader>()));
        services.AddScoped<IPlateLookupProvider>(sp => new ApiBrasilProvider(
            sp.GetRequiredService<IHttpClientFactory>(),
            sp.GetRequiredService<ILogger<ApiBrasilProvider>>(),
            sp.GetService<IIntegrationSettingsReader>()));

        services.AddScoped(sp => new PlateLookupService(
            sp.GetRequiredService<Infrastructure.Data.AppDbContext>(),
            sp.GetServices<IPlateLookupProvider>(),
            sp.GetRequiredService<IFipeClient>(),
            sp.GetRequiredService<ILogger<PlateLookupService>>(),
            sp.GetService<IIntegrationSettingsReader>()));

        services.AddScoped<MileageService>();
        services.AddScoped<LeitoresDeOutrosModulos>();

        // Veículos de demonstração (PLANO §4.1): hook idempotente no seed demo.
        SeedData.RegistrarVeiculos();

        return services;
    }
}
