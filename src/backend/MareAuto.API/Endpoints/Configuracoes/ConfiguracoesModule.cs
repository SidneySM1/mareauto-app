using MareAuto.Infrastructure.Services.Settings;

namespace MareAuto.API.Endpoints.Configuracoes;

/// <summary>
/// Registro de DI do módulo configurações (PLANO §3: cada módulo expõe <c>Add&lt;Modulo&gt;()</c>; o
/// integrador chama em <c>Program.cs</c>).
///
/// Dois serviços, os dois com ESCOPO — nada de singleton com fábrica que resolve
/// <c>AppDbContext</c>, que compila e explode na primeira chamada (armadilha paga na Onda 1).
///
/// <b>Sem worker e sem hook de seed</b>: não há nada para rodar em segundo plano aqui, e os padrões
/// desta tela já são semeados por quem os possui — <c>TenantSettings</c> pelo
/// <c>SeedData.ProvisionarTenantAsync</c> (termos e chips), baias e horários pelo hook do módulo
/// <c>agenda</c>, modelos de checklist pelo hook do módulo <c>execucao</c> e tipos de manutenção
/// pelo hook do módulo <c>manutencao</c>. Registrar um segundo seed aqui criaria duas listas de
/// baias padrão, e a segunda sairia do ar na primeira mudança.
///
/// Os serviços dos módulos vizinhos (<c>IChecklistService</c> de <c>execucao</c>,
/// <c>IMaintenancePlanCalculator</c> de <c>manutencao</c>) <b>não</b> são registrados aqui: são
/// consultados por <c>IServiceProvider.GetService</c> no endpoint, para a tela subir com a aba
/// desabilitada quando o vizinho não está na árvore.
///
/// As rotas não precisam de nada aqui: o <c>MapeamentoDeModulos</c> da fundação varre o assembly e
/// mapeia todo <c>IEndpointModule</c>.
/// </summary>
public static class ConfiguracoesModule
{
    public static IServiceCollection AddConfiguracoes(this IServiceCollection services)
    {
        services.AddScoped<ITenantSettingsService, TenantSettingsService>();
        services.AddScoped<IBaiasEHorariosService, BaiasEHorariosService>();

        return services;
    }
}
