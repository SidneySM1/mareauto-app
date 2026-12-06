using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Customers;

namespace MareAuto.API.Endpoints.Clientes;

/// <summary>
/// Registro de DI do módulo `clientes` (PLANO §3). O integrador chama <c>services.AddClientes()</c>
/// em <c>Program.cs</c>; as rotas já são mapeadas sozinhas pela varredura de <c>IEndpointModule</c>.
/// Também registra o hook de seed demo (30 clientes de PLANO §4.1).
/// </summary>
public static class ClientesModule
{
    public static IServiceCollection AddClientes(this IServiceCollection services)
    {
        services.AddScoped<IConsentService, ConsentService>();
        services.AddScoped<ICustomerSearchService, CustomerSearchService>();
        services.AddScoped<ICustomerLgpdService, CustomerLgpdService>();
        services.AddSingleton<ICustomerImportService, CustomerImportService>();
        services.AddScoped<ICepCnpjClient, CepCnpjClient>();

        // Timeout curto de propósito: ViaCEP/BrasilAPI preenchem campos por conveniência e não
        // podem segurar o cadastro (que só exige nome + telefone).
        services.AddHttpClient(CepCnpjClient.HttpClientName, http =>
        {
            http.Timeout = TimeSpan.FromSeconds(4);
            http.DefaultRequestHeaders.UserAgent.ParseAdd("MareAuto/1.0");
        });

        // Idempotente: só semeia se o tenant demo ainda não tem clientes.
        SeedData.Demo.Add(SeedData.SeedClientesDemoAsync);

        return services;
    }
}
