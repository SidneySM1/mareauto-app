using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Warranties;
using MareAuto.Infrastructure.Services.Warranties.Jobs;

namespace MareAuto.API.Endpoints.Garantia;

/// <summary>
/// Registro de DI do módulo <c>garantia</c> (PLANO §3). O integrador chama <c>services.AddGarantia();</c>
/// em <c>Program.cs</c>, DEPOIS de <c>AddOs()</c> — não por dependência de DI (nada aqui exige tipo do
/// <c>os</c>), mas porque a ordem das chamadas é a ordem dos HOOKS DE SEED: as garantias demo saem das
/// OS entregues, que precisam existir primeiro. As rotas se mapeiam sozinhas pela varredura de
/// <c>IEndpointModule</c>.
///
/// TUDO COM ESCOPO, NADA SINGLETON: cada serviço aqui resolve <c>AppDbContext</c>. Um singleton cuja
/// fábrica pede serviço com escopo compila e estoura na primeira chamada (notas da Onda 1).
/// </summary>
public static class GarantiaModule
{
    public static IServiceCollection AddGarantia(this IServiceCollection services)
    {
        // Porta de leitura do módulo `orcamento` (quote_items pode não existir ainda; degrada em
        // silêncio). O integrador pode trocar por uma implementação tipada sem mexer no serviço.
        services.AddScoped<IGarantiaQuotePort, GarantiaQuotePort>();

        services.AddScoped<IWarrantyService, WarrantyService>();

        // Jobs de tempo (IScheduledJob) — executados pelo SchedulerWorker da fundação, tick de 1 min.
        // `warranty.generation` é a rede de segurança da geração em T26 e do `warranty.claimed`
        // (ver o comentário da classe); `warranty.expiration` derruba por data/km.
        // O `warranty.expiring` (aviso 15 dias antes) é do módulo `lembretes` (NOTIFICACOES §7) e lê
        // `IWarrantyService.AVencerAsync` — não é registrado aqui.
        services.AddScoped<IScheduledJob, WarrantyGenerationJob>();
        services.AddScoped<IScheduledJob, WarrantyExpirationJob>();

        // Hook de seed idempotente: garantias de demonstração, algumas expirando (PLANO §4.1).
        SeedData.RegistrarHooksGarantia();

        return services;
    }
}
