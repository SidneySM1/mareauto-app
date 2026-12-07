using MareAuto.Infrastructure.Services.Tecnico;

namespace MareAuto.API.Endpoints.Tecnico;

/// <summary>
/// Registro de DI do módulo <c>tecnico</c> (PLANO §3: cada módulo expõe <c>Add&lt;Modulo&gt;()</c>; o
/// integrador chama em <c>Program.cs</c>).
///
/// É curto porque o módulo é curto: um serviço com escopo (lê <c>AppDbContext</c>, então nunca
/// singleton — armadilha paga na Onda 1: compila e explode na primeira chamada) e o hook de seed de
/// demonstração.
///
/// Sem flag de módulo (API §26): não custa nada ligado e não há o que configurar. Sem
/// <c>IScheduledJob</c>: nada aqui acontece por tempo. Sem worker, sem evento de notificação —
/// consultar um diagrama não gera mensagem para ninguém.
///
/// <see cref="BuscasProntas"/> não é registrado: é classe estática, não toca no banco e não tem
/// estado. As rotas também não precisam de nada aqui — o <c>MapeamentoDeModulos</c> da fundação
/// varre o assembly e mapeia todo <c>IEndpointModule</c>.
/// </summary>
public static class TecnicoModule
{
    public static IServiceCollection AddTecnico(this IServiceCollection services)
    {
        services.AddScoped<ITechnicalLinkService, TechnicalLinkService>();

        // Links de demonstração no tenant demo (nada no provisionamento de uma oficina de verdade:
        // o acervo é o que ELA achou, e nascer com link de outra pessoa seria ruído).
        TecnicoSeedDefaults.RegistrarHooks();

        return services;
    }
}
