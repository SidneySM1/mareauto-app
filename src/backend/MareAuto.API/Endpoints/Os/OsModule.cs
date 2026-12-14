using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Customers;
using MareAuto.Infrastructure.Services.Finance;
using MareAuto.Infrastructure.Services.Maintenance;
using MareAuto.Infrastructure.Services.Media;
using MareAuto.Infrastructure.Services.Messaging;
using MareAuto.Infrastructure.Services.ServiceOrders;
using MareAuto.Infrastructure.Services.ServiceOrders.Jobs;
using MareAuto.Infrastructure.Services.Vehicles;
using MareAuto.Infrastructure.Services.Warranties;
using MareAuto.Infrastructure.Workers;

namespace MareAuto.API.Endpoints.Os;

/// <summary>
/// Registro de DI do módulo <c>os</c> (PLANO §3). O integrador chama <c>services.AddOs();</c> em
/// <c>Program.cs</c>, DEPOIS de <c>AddClientes()</c>, <c>AddVeiculos()</c>, <c>AddCatalogo()</c> e
/// <c>AddManutencao()</c> — não por dependência de DI (as fábricas abaixo resolvem o que falta como
/// OPCIONAL), mas porque a ordem das chamadas é a ordem dos HOOKS DE SEED: a OS demo precisa dos
/// clientes e veículos já semeados. As rotas se mapeiam sozinhas pela varredura de
/// <c>IEndpointModule</c>.
///
/// TUDO COM ESCOPO, NADA SINGLETON: cada serviço aqui resolve <c>AppDbContext</c>. Um singleton cuja
/// fábrica pede serviço com escopo compila e estoura na primeira chamada — foi o 500 da integração de
/// 06/12/2026 (notas da Onda 1, armadilha 1).
/// </summary>
public static class OsModule
{
    private static bool _seedRegistrado;

    public static IServiceCollection AddOs(this IServiceCollection services)
    {
        // Ponte de leitura para orçamento/execução/garantia (tabelas de módulos que podem não existir).
        services.AddScoped<OsBridge>();
        services.AddScoped<OsLinks>();

        // OsTermos usa o ITemplateRenderer do módulo `mensagens` QUANDO registrado; sem ele, cai na
        // substituição simples — por isso GetService, e não GetRequiredService.
        services.AddScoped(sp => new OsTermos(
            sp.GetRequiredService<AppDbContext>(),
            sp.GetService<ITemplateRenderer>()));

        // MileageService é do módulo `veiculos` (mantém CurrentMileage e a média de RN-06) e
        // IMaintenanceRecordService é do `manutencao` (RN-29). Ambos OPCIONAIS: sem eles a OS nasce e
        // é entregue, só não alimenta km/plano preventivo.
        services.AddScoped<IServiceOrderService>(sp => new ServiceOrderService(
            sp.GetRequiredService<AppDbContext>(),
            sp.GetRequiredService<IUnitOfWork>(),
            sp.GetRequiredService<IActivityLogger>(),
            sp.GetRequiredService<INumberSequence>(),
            sp.GetRequiredService<OsBridge>(),
            sp.GetRequiredService<OsLinks>(),
            sp.GetRequiredService<ILogger<ServiceOrderService>>(),
            sp.GetService<MileageService>()));

        services.AddScoped(sp => new AttachmentService(
            sp.GetRequiredService<AppDbContext>(),
            sp.GetRequiredService<IFileStorage>(),
            sp.GetRequiredService<IActivityLogger>(),
            sp.GetRequiredService<IConfiguration>()));

        // Conversão de vídeo (ffmpeg): o anexo sobe como o celular gravou e o `VideoWorker` o
        // encolhe depois, para o mecânico não esperar com o carro na frente dele. Sem ffmpeg no
        // ambiente (`Video:FfmpegPath` vazio) o worker não sai do lugar e nada aqui quebra — o
        // vídeo original continua servível.
        services.AddScoped<ConversorDeVideo>();
        services.AddHostedService<VideoWorker>();

        // O consentimento de marketing do termo de entrada é do `clientes` (RN-08): opcional.
        services.AddScoped(sp => new AcceptanceService(
            sp.GetRequiredService<AppDbContext>(),
            sp.GetRequiredService<AttachmentService>(),
            sp.GetRequiredService<IActivityLogger>(),
            sp.GetService<IConsentService>()));

        services.AddScoped(sp => new CheckInService(
            sp.GetRequiredService<AppDbContext>(),
            sp.GetRequiredService<IUnitOfWork>(),
            sp.GetRequiredService<IActivityLogger>(),
            sp.GetRequiredService<AcceptanceService>(),
            sp.GetRequiredService<AttachmentService>(),
            sp.GetRequiredService<OsTermos>(),
            sp.GetService<MileageService>(),
            // Só para montar o OsContexto do evento das fotos da entrada (OS-04).
            sp.GetRequiredService<IServiceOrderService>()));

        services.AddScoped(sp => new DeliveryService(
            sp.GetRequiredService<AppDbContext>(),
            sp.GetRequiredService<IUnitOfWork>(),
            sp.GetRequiredService<IActivityLogger>(),
            sp.GetRequiredService<IServiceOrderService>(),
            sp.GetRequiredService<AcceptanceService>(),
            sp.GetRequiredService<OsBridge>(),
            sp.GetRequiredService<OsLinks>(),
            sp.GetRequiredService<OsTermos>(),
            sp.GetService<MileageService>(),
            sp.GetService<IMaintenanceRecordService>(),
            // GetService e não GetRequiredService: sem os módulos `garantia` e `financeiro` a
            // entrega continua funcionando, só não grava garantia nem comissão aqui (os jobs
            // desses módulos cobrem depois, com atraso de um tick).
            sp.GetService<IWarrantyService>(),
            sp.GetService<ICommissionService>()));

        services.AddScoped<PrintService>();
        services.AddScoped<TimelineService>();

        // Jobs de tempo (IScheduledJob) — executados pelo SchedulerWorker da fundação, 1 min de tick.
        services.AddScoped<IScheduledJob, PromisedAtOverdueJob>();
        services.AddScoped<IScheduledJob, ReadyNotCollectedJob>();
        services.AddScoped<IScheduledJob, StaleOsJob>();

        // Hook de seed idempotente: OS históricas de demonstração (PLANO §4.1).
        if (!_seedRegistrado)
        {
            SeedData.Demo.Add(SeedData.SeedOsDemoAsync);
            _seedRegistrado = true;
        }

        return services;
    }
}
