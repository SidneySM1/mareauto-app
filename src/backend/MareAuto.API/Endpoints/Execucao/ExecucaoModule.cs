using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Execution;

namespace MareAuto.API.Endpoints.Execucao;

/// <summary>
/// Registro de DI do módulo <c>execucao</c> (PLANO §3.8). O integrador chama
/// <c>services.AddExecucao();</c> em <c>Program.cs</c>, <b>depois</b> de <c>AddOs()</c>,
/// <c>AddCatalogo()</c> e <c>AddManutencao()</c> — não por dependência de DI (o módulo pede
/// <c>IServiceOrderService</c> como obrigatório, e esse vem do <c>AddOs()</c>), mas porque a ordem
/// das chamadas é a ordem dos HOOKS DE SEED: os itens do checklist padrão se ligam ao tipo de
/// manutenção pelo código, e a OS de demonstração precisa existir antes do apontamento demo.
/// As rotas se mapeiam sozinhas pela varredura de <c>IEndpointModule</c>.
///
/// TUDO COM ESCOPO, NADA SINGLETON: cada serviço aqui resolve <c>AppDbContext</c>. Singleton com
/// fábrica que pede serviço com escopo compila e estoura na primeira chamada (armadilha conhecida
/// deste repositório).
/// </summary>
public static class ExecucaoModule
{
    private static bool _seedRegistrado;

    public static IServiceCollection AddExecucao(this IServiceCollection services)
    {
        // Ponte de leitura/escrita nos itens do orçamento (tabelas do módulo `orcamento`, que podem
        // não existir ainda: a ponte degrada em silêncio).
        services.AddScoped<ExecucaoBridge>();

        services.AddScoped<IWorkLogService, WorkLogService>();
        services.AddScoped<IPartRequestService, PartRequestService>();
        services.AddScoped<IChecklistService, ChecklistService>();
        services.AddScoped<IReadyService, ReadyService>();
        services.AddScoped<PatioService>();

        // Hooks de seed idempotentes: modelos de checklist padrão por oficina (PorTenant) e os dados
        // de demonstração do pátio (Demo).
        if (!_seedRegistrado)
        {
            SeedData.RegistrarHooksExecucao();
            _seedRegistrado = true;
        }

        return services;
    }
}
