using System.Text.Json.Serialization;
using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Notifications;
using MareAuto.Infrastructure.Services.Security;
using MareAuto.Infrastructure.Services.Storage;
using MareAuto.Infrastructure.Workers;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace MareAuto.API.Endpoints.Auth;

/// <summary>
/// Registro de DI da fundação (PLANO §3: cada módulo expõe <c>Add&lt;Modulo&gt;()</c>). Serviços de segurança,
/// armazenamento local, auditoria, numeração, unit of work, despachante no-op (substituível com
/// <c>TryAdd</c>) e o <see cref="SchedulerWorker"/>. O <c>AppDbContext</c>, autenticação, tenant, rate
/// limit e CORS ficam em <c>Program.cs</c>/<c>Hospedagem</c> porque dependem do ambiente.
/// </summary>
public static class FundacaoModule
{
    public static IServiceCollection AddFundacao(this IServiceCollection services, IConfiguration cfg)
    {
        services.AddMemoryCache();
        services.AddHttpClient();

        // Enums como string e camelCase em toda resposta (API §0).
        services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
            o.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
        });

        services.AddSingleton<IEncryptionService>(_ => new EncryptionService(cfg));
        services.AddSingleton<IPublicLinkTokens>(_ => new PublicLinkTokens(cfg));
        services.AddSingleton<IPasswordService, PasswordService>();
        services.AddSingleton<JwtService>();
        services.AddSingleton<IFileStorage>(sp => new LocalFileStorage(cfg, sp.GetService<IHostEnvironment>()));

        services.AddScoped<IActivityLogger, ActivityLogger>();
        services.AddScoped<INumberSequence, NumberSequenceService>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        // O módulo `mensagens` registra o NotificationDispatcher real ANTES de AddFundacao ganhar; TryAdd respeita.
        services.TryAddScoped<INotificationDispatcher, NoopNotificationDispatcher>();

        services.AddHostedService<SchedulerWorker>();
        return services;
    }
}
