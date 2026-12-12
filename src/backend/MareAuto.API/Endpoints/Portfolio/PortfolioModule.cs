using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Portfolio;

namespace MareAuto.API.Endpoints.Portfolio;

/// <summary>
/// Registro de DI do módulo <c>portfolio</c> (PLANO §3). O integrador chama
/// <c>services.AddPortfolio();</c> em <c>Program.cs</c> DEPOIS de <c>AddCatalogo()</c> — não por
/// dependência de container (o serviço só pede <c>AppDbContext</c>), mas porque a vitrine É o
/// catálogo filtrado: o hook de seed da demonstração precisa dos itens de catálogo já semeados para
/// a página abrir com serviço na tela. As rotas se mapeiam sozinhas pela varredura de
/// <c>IEndpointModule</c>.
///
/// TUDO COM ESCOPO, NADA SINGLETON: os dois serviços resolvem <c>AppDbContext</c>. O contador de
/// visitas é a exceção aparente — ele abre o PRÓPRIO escopo para gravar fora da requisição —, e
/// mesmo ele é registrado com escopo, porque o que ele guarda (a fábrica de escopos) é singleton por
/// natureza e o que ele faz é curto.
/// </summary>
public static class PortfolioModule
{
    public static IServiceCollection AddPortfolio(this IServiceCollection services)
    {
        services.AddScoped<PortfolioService>();

        // POR-04: o contador de visualizações da página pública. Fora da transação da resposta de
        // propósito — ver ContadorDeVisitasDoPortfolio.
        services.AddScoped<ContadorDeVisitasDoPortfolio>();

        // Hook de seed idempotente (a vitrine do tenant de demonstração), do módulo de dados.
        SeedData.RegistrarHooksPortfolio();

        return services;
    }
}
