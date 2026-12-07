using MareAuto.Infrastructure.Services.Ai;

namespace MareAuto.API.Endpoints.Ia;

/// <summary>
/// Registro de DI dos três usos de IA da OS (IA-01, IA-02 e IA-03). O integrador chama
/// <c>services.AddIa();</c> em <c>Program.cs</c> DEPOIS de <c>AddIntegracoes()</c> — é de lá que vêm
/// o <c>IKyLlmClient</c> e o <c>IIntegrationSettingsReader</c> que estes serviços resolvem.
///
/// TUDO COM ESCOPO, NADA SINGLETON: o <see cref="IaContextoLoader"/> resolve <c>AppDbContext</c>, que
/// é com escopo. Um singleton cuja fábrica pede serviço de escopo COMPILA e estoura na primeira
/// chamada — a mesma armadilha documentada no <c>RadarModule</c>.
///
/// Nenhum worker, nenhum <c>IScheduledJob</c> e nenhum hook de seed: os três usos são INTERATIVOS
/// (alguém clica um botão e espera). Não há nada aqui que rode sozinho, de propósito — IA que roda
/// sozinha gasta crédito sem ninguém pedir.
/// </summary>
public static class IaModule
{
    public static IServiceCollection AddIa(this IServiceCollection services)
    {
        // Leitura do contexto da OS e a fronteira de LGPD do prompt.
        services.AddScoped<IaContextoLoader>();
        services.AddScoped<IaFactsBuilder>();
        services.AddScoped<IaDisponibilidade>();

        // Os três usos.
        services.AddScoped<IaDiagnosticoService>();
        services.AddScoped<IaOrcamentoService>();
        services.AddScoped<IaMensagemService>();

        return services;
    }
}
