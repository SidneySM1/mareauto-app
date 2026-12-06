using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Survey;
using MareAuto.Infrastructure.Services.Survey.Jobs;

namespace MareAuto.API.Endpoints.Pesquisa;

/// <summary>
/// Registro de DI do módulo `pesquisa` (PLANO §3). O integrador chama <c>services.AddPesquisa()</c>
/// em <c>Program.cs</c>; as rotas já são mapeadas sozinhas pela varredura de <c>IEndpointModule</c>.
///
/// Tudo <c>AddScoped</c>: os três serviços dependem do <c>AppDbContext</c>, que é com escopo
/// (singleton com fábrica resolvendo serviço de escopo compila e explode na primeira chamada). O
/// <c>SurveySendJob</c> é resolvido pelo <c>SchedulerWorker</c> da fundação dentro de um escopo por
/// tenant, então também é <c>Scoped</c>.
/// </summary>
public static class PesquisaModule
{
    public static IServiceCollection AddPesquisa(this IServiceCollection services)
    {
        services.AddScoped<IPesquisaOsPort, PesquisaOsPort>();
        services.AddScoped<ISurveyService, SurveyService>();

        // Regra de tempo do módulo (SAT-01a): SurveyDelayHours após a entrega dispara survey.sent.
        services.AddScoped<IScheduledJob, SurveySendJob>();

        // Idempotente: só semeia as 4 pesquisas demo se o tenant ainda não tem nenhuma.
        SeedData.RegistrarHooksPesquisa();

        return services;
    }
}
