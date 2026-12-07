using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Services.NiveisEquipe;
using MareAuto.Infrastructure.Services.NiveisEquipe.Jobs;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MareAuto.API.Endpoints.NiveisEquipe;

/// <summary>
/// Registro de DI do LADO EQUIPE do módulo <c>niveis</c> (PLANO §3: cada módulo expõe
/// <c>Add&lt;Modulo&gt;()</c>; o integrador chama em <c>Program.cs</c>).
///
/// <para>
/// Tudo com ESCOPO — nada de singleton resolvendo <c>AppDbContext</c>, que compila e explode na
/// primeira chamada (armadilha paga na Onda 1).
/// </para>
///
/// <para>
/// As rotas não precisam de nada aqui: o <c>MapeamentoDeModulos</c> da fundação varre o assembly e
/// mapeia todo <c>IEndpointModule</c>.
/// </para>
///
/// <para>
/// <b>O seed NÃO é registrado aqui</b>, e isso é de propósito: <c>SeedData*.cs</c> é de outro dono.
/// A fonte dos degraus padrão é <see cref="NiveisEquipeSeedDefaults.GarantirPadroesAsync"/>, pronta
/// para o integrador chamar de um hook <c>PorTenant</c> (ver o relatório, item 6).
/// </para>
/// </summary>
public static class NiveisEquipeModule
{
    /// <summary>
    /// O lado equipe inteiro: métricas, serviço, a porta de leitura e o job das 02:00.
    ///
    /// <para>
    /// <see cref="ITeamLevelReader"/> entra com <c>AddScoped</c> (e não <c>TryAdd</c>): quem consome
    /// os efeitos registra a implementação NEUTRA com <c>TryAddScoped</c> no próprio
    /// <c>Add&lt;Modulo&gt;()</c>, e a real tem de vencer. Se este registro usasse <c>TryAdd</c>, a
    /// ordem dos <c>Add&lt;Modulo&gt;()</c> em <c>Program.cs</c> passaria a decidir silenciosamente
    /// se os níveis fazem efeito — exatamente o tipo de acoplamento invisível que não se depura.
    /// </para>
    /// </summary>
    public static IServiceCollection AddNiveisEquipe(this IServiceCollection services)
    {
        services.AddScoped<MetricasDaEquipe>();
        services.AddScoped<INiveisEquipeService, NiveisEquipeService>();
        services.AddScoped<ITeamLevelReader, TeamLevelReader>();

        // niveis.equipe às 02:00 do fuso da oficina (NIVEIS §4). Quem executa é o SchedulerWorker da
        // fundação, então NÃO há worker próprio aqui.
        services.AddScoped<IScheduledJob, NiveisEquipeJob>();

        return services;
    }

    /// <summary>
    /// A porta NEUTRA, para <c>orcamento</c>, <c>financeiro</c> e <c>execucao</c> chamarem no próprio
    /// <c>Add&lt;Modulo&gt;()</c>: com <c>AddNiveisEquipe()</c> registrado, este <c>TryAdd</c> não faz
    /// nada; sem ele, os consumidores continuam funcionando com "sem nível, sem efeito".
    ///
    /// <para>
    /// Existe como método em vez de uma linha solta em cada módulo para o consumidor não precisar
    /// conhecer o nome da classe neutra — e para ser um lugar só caso a porta cresça.
    /// </para>
    /// </summary>
    public static IServiceCollection AddNiveisEquipeNeutro(this IServiceCollection services)
    {
        services.TryAddScoped<ITeamLevelReader, TeamLevelReaderNeutro>();
        return services;
    }
}
