using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Reports;
using MareAuto.Infrastructure.Services.Reports.Jobs;

namespace MareAuto.API.Endpoints.Relatorios;

/// <summary>
/// Registro de DI do módulo <c>relatorios</c> (PLANO §3.19). O integrador chama
/// <c>services.AddRelatorios();</c> em <c>Program.cs</c>, **por último** entre os módulos: não por
/// dependência de DI (nada aqui exige tipo de outro módulo — é tudo leitura por <c>AppDbContext</c>
/// ou por tabela opcional), mas porque a ordem das chamadas é a ordem dos HOOKS DE SEED, e o
/// histórico de resumos do demo CONTA as OS, os pagamentos e os orçamentos que os outros seeds
/// criam. O hook está em <c>DemoAposPlano</c>, que roda depois de toda a fila <c>Demo</c>, então
/// uma ordem errada não estraga o seed — mas a intenção fica explícita.
///
/// TUDO COM ESCOPO, NADA SINGLETON: cada serviço aqui resolve <c>AppDbContext</c>, que é com
/// escopo. Um singleton cuja fábrica pede serviço de escopo COMPILA e estoura na primeira chamada;
/// os dois <c>IScheduledJob</c> são resolvidos pelo <c>SchedulerWorker</c> da fundação dentro de um
/// escopo por tenant, então também são <c>Scoped</c>.
///
/// As rotas (<c>/api/inicio</c> e <c>/api/relatorios</c>) se mapeiam sozinhas pela varredura de
/// <c>IEndpointModule</c> — este método não as registra.
/// </summary>
public static class RelatoriosModule
{
    public static IServiceCollection AddRelatorios(this IServiceCollection services)
    {
        // Pontes para módulos OPCIONAIS que podem não estar na árvore (radar, estoque): leem a
        // tabela pelo modelo do EF e degradam para "indisponível" em vez de lançar. Concretas (e não
        // por interface) porque não há implementação alternativa — a alternativa é não existir.
        services.AddScoped<RadarParaRelatorios>();
        services.AddScoped<EstoqueParaRelatorios>();

        services.AddScoped<IReportsService, ReportsService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<ISummaryService, SummaryService>();

        // Resumos agendados (REL-03, P2), executados pelo SchedulerWorker da fundação:
        //   daily_owner → DailySummaryHour (19h local), uma vez por dia
        //   weekly      → segunda 08:00, desligado por padrão (WeeklySummaryEnabled = false)
        services.AddScoped<IScheduledJob, DailySummaryJob>();
        services.AddScoped<IScheduledJob, WeeklySummaryJob>();

        // Hook de seed idempotente: o histórico de resumos do demo nasce com conteúdo (PLANO §4.1).
        SeedData.RegistrarHooksRelatorios();

        return services;
    }
}
