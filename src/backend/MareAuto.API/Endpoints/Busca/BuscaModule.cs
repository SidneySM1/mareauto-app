using MareAuto.Infrastructure.Services.Search;

namespace MareAuto.API.Endpoints.Busca;

/// <summary>
/// Registro de DI do módulo <c>busca</c> (PLANO §3.22). O integrador chama <c>services.AddBusca();</c>
/// em <c>Program.cs</c>; a rota <c>/api/busca</c> se mapeia sozinha pela varredura de
/// <c>IEndpointModule</c>.
///
/// Posição na lista: depois de <c>AddClientes()</c>, porque <see cref="GlobalSearchService"/> resolve
/// <c>ICustomerSearchService</c> (dono: módulo <c>clientes</c>) para usar EXATAMENTE a consulta da
/// lista de clientes. Como tudo tem escopo, a ordem das chamadas não muda a resolução — mas deixar
/// junto dos módulos de cadastro ajuda quem lê o <c>Program.cs</c> depois.
///
/// ESCOPO, NUNCA SINGLETON: o serviço resolve <c>AppDbContext</c>. Um singleton cuja fábrica pede
/// serviço com escopo compila e estoura na primeira chamada (notas da Onda 1).
///
/// Sem worker, sem <c>IScheduledJob</c> e sem hook de seed: a busca é só leitura do que os outros
/// módulos já gravaram (nada para semear, nada para rodar no relógio).
/// </summary>
public static class BuscaModule
{
    public static IServiceCollection AddBusca(this IServiceCollection services)
    {
        services.AddScoped<IGlobalSearchService, GlobalSearchService>();
        return services;
    }
}
