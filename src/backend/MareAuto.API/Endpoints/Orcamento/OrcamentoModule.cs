using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Ai;
using MareAuto.Infrastructure.Services.Catalog;
using MareAuto.Infrastructure.Services.Niveis;
using MareAuto.Infrastructure.Services.NiveisEquipe;
using MareAuto.Infrastructure.Services.Quotes;
using MareAuto.Infrastructure.Services.Quotes.Jobs;
using MareAuto.Infrastructure.Services.ServiceOrders;

namespace MareAuto.API.Endpoints.Orcamento;

/// <summary>
/// Registro de DI do módulo <c>orcamento</c> (PLANO §3). O integrador chama
/// <c>services.AddOrcamento();</c> em <c>Program.cs</c> DEPOIS de <c>AddCatalogo()</c> e
/// <c>AddOs()</c> — não por dependência de container (as fábricas abaixo resolvem o catálogo e a IA
/// como OPCIONAIS), mas porque a ordem das chamadas é a ordem dos HOOKS DE SEED: o orçamento demo
/// precisa das OS e dos itens de catálogo já semeados. As rotas se mapeiam sozinhas pela varredura
/// de <c>IEndpointModule</c>.
///
/// TUDO COM ESCOPO, NADA SINGLETON: cada serviço aqui resolve <c>AppDbContext</c>. Um singleton cuja
/// fábrica pede serviço com escopo compila e estoura na primeira chamada (armadilha 3 das notas de
/// integração).
/// </summary>
public static class OrcamentoModule
{
    private static bool _seedRegistrado;

    public static IServiceCollection AddOrcamento(this IServiceCollection services)
    {
        // ORC-13: o PDF do orçamento. Vem ANTES do QuoteService porque ele o recebe.
        services.AddScoped<OrcamentoPdfService>();

        // ICatalogSearchService é do módulo `catalogo`: sem ele, item de catálogo e kit respondem
        // `nao_encontrado` e o item avulso continua funcionando — por isso GetService.
        services.AddScoped(sp => new QuoteService(
            sp.GetRequiredService<AppDbContext>(),
            sp.GetRequiredService<IUnitOfWork>(),
            sp.GetRequiredService<IActivityLogger>(),
            sp.GetRequiredService<IServiceOrderService>(),
            sp.GetRequiredService<OsLinks>(),
            sp.GetRequiredService<ILogger<QuoteService>>(),
            sp.GetService<ICatalogSearchService>(),
            // Níveis (NIVEIS §1.4 e §3.3): o do CLIENTE sugere o desconto e o da EQUIPE amplia o
            // limite de desconto sem aprovação. `GetService` pelo mesmo motivo do catálogo — e NÃO
            // `AddNiveisClienteNeutro()`: `AddNiveisCliente()` registra a porta REAL com `TryAdd` e
            // é chamado DEPOIS deste módulo no Program.cs, então um `TryAdd` da neutra aqui entraria
            // primeiro, venceria, e o módulo de níveis inteiro viraria selo decorativo outra vez —
            // sem erro nenhum, que é o pior tipo de falha. Nula aqui = porta neutra no serviço.
            sp.GetService<ITierReader>(),
            sp.GetService<ITeamLevelReader>(),
            sp.GetRequiredService<OrcamentoPdfService>()));

        services.AddScoped(sp => new QuoteApprovalService(
            sp.GetRequiredService<AppDbContext>(),
            sp.GetRequiredService<IUnitOfWork>(),
            sp.GetRequiredService<IActivityLogger>(),
            sp.GetRequiredService<IServiceOrderService>(),
            sp.GetRequiredService<QuoteService>(),
            sp.GetRequiredService<AcceptanceService>(),
            sp.GetRequiredService<OsLinks>()));

        services.AddScoped<EstimateService>();

        // ORC-12: a porta que o webhook de entrada usa para aprovar pela resposta do cliente.
        // Quem recebe a resposta é o módulo `mensagens`; quem sabe aprovar é este.
        services.AddScoped<IAprovacaoPorResposta, AprovacaoPorResposta>();

        // Jobs de tempo (IScheduledJob) — executados pelo SchedulerWorker da fundação, tick de 1 min.
        services.AddScoped<IScheduledJob, QuoteExpirationJob>();
        services.AddScoped<IScheduledJob, QuoteReminderJob>();

        // Hook de seed idempotente: orçamentos das OS de demonstração (PLANO §4.1).
        if (!_seedRegistrado)
        {
            SeedData.Demo.Add(SeedData.SeedOrcamentoDemoAsync);
            _seedRegistrado = true;
        }

        return services;
    }
}
