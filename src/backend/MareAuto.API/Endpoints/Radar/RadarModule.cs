using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Radar;
using MareAuto.Infrastructure.Services.Radar.Jobs;
using MareAuto.Infrastructure.Workers;

namespace MareAuto.API.Endpoints.Radar;

/// <summary>
/// Registro de DI do módulo <c>radar</c> (PLANO §3.13). O integrador chama <c>services.AddRadar();</c>
/// em <c>Program.cs</c> DEPOIS de <c>AddVeiculos()</c>, <c>AddManutencao()</c>, <c>AddCatalogo()</c>,
/// <c>AddMensagens()</c>, <c>AddIntegracoes()</c>, <c>AddOs()</c>, <c>AddOrcamento()</c> e
/// <c>AddAgenda()</c> — não por dependência de DI (o Radar resolve o que é opcional pelo
/// <c>IServiceProvider</c>), mas porque a ordem das chamadas é a ordem dos HOOKS DE SEED: a fila de
/// demonstração sai de veículos, planos recalculados, OS entregues e catálogo que precisam existir
/// primeiro. As rotas se mapeiam sozinhas pela varredura de <c>IEndpointModule</c>.
///
/// TUDO COM ESCOPO, NADA SINGLETON: cada serviço aqui resolve <c>AppDbContext</c>, que é com escopo.
/// Um singleton cuja fábrica pede serviço de escopo COMPILA e estoura na primeira chamada. O
/// <c>RadarWorker</c> é a exceção de propósito — é <c>BackgroundService</c> (singleton por natureza)
/// e abre um escopo por tenant em cada tick, como o resto dos workers da fundação.
///
/// Os três <c>IScheduledJob</c> são o módulo funcionando sem ninguém olhando: sem eles, sugestão
/// vencida ficaria no deck para sempre, ninguém saberia que o cliente não respondeu e a OS em
/// Contato nunca seria encerrada.
/// </summary>
public static class RadarModule
{
    public static IServiceCollection AddRadar(this IServiceCollection services)
    {
        // Regras puras (sem estado): poderiam ser singleton, mas ficam com escopo pelo mesmo motivo
        // de sempre — alguém acrescenta uma dependência de banco amanhã e o singleton estoura.
        services.AddScoped<RadarSignalEvaluator>();
        services.AddScoped<RadarScorer>();
        services.AddScoped<RadarSelector>();
        services.AddScoped<RadarFactsBuilder>();

        // Leitura do universo + geração do lote.
        services.AddScoped<RadarDataLoader>();
        services.AddScoped<RadarTextService>();
        services.AddScoped<RadarGenerator>();

        // Fila do deck e as decisões (pular, adiar, não se aplica, desfazer) e o Match.
        services.AddScoped<RadarQueueService>();
        services.AddScoped<RadarMatchService>();

        // Regras de tempo, executadas pelo SchedulerWorker da fundação:
        //   radar.expiration  → expira vencidas e devolve as adiadas elegíveis (passo 2 do pipeline)
        //   radar.no_reply    → RadarContactNoReplyHours sem resposta → in-app à fila da OS
        //   radar.auto_cancel → RadarContactAutoCancelDays → T06 com motivo "sem_retorno"
        services.AddScoped<IScheduledJob, RadarExpirationJob>();
        services.AddScoped<IScheduledJob, RadarNoReplyJob>();
        services.AddScoped<IScheduledJob, RadarAutoCancelJob>();

        // Lote das 03:00 + refil + troca do texto de fallback por texto de IA.
        services.AddHostedService<RadarWorker>();

        // Hook de seed idempotente: o deck de demonstração nasce com cartões (PLANO §4.1).
        SeedData.RegistrarHooksRadar();

        return services;
    }
}
