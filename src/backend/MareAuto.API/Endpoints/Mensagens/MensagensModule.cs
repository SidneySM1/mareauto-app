using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Messaging;
using MareAuto.Infrastructure.Services.Push;
using MareAuto.Infrastructure.Workers;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MareAuto.API.Endpoints.Mensagens;

/// <summary>
/// Registro de DI do módulo <c>mensagens</c> (PLANO §3).
///
/// IMPORTANTE para quem integra: <c>AddMensagens()</c> precisa ser chamado **DEPOIS** de
/// <c>AddFundacao()</c> em <c>Program.cs</c>. A fundação registra o <c>NoopNotificationDispatcher</c>
/// com <c>TryAddScoped</c>, e aqui usamos <c>Replace</c> para o <see cref="NotificationDispatcher"/>
/// real ganhar de qualquer jeito — mas a ordem documentada é: fundação primeiro, módulos depois.
/// </summary>
public static class MensagensModule
{
    public static IServiceCollection AddMensagens(this IServiceCollection services)
    {
        // Pipeline de NOTIFICACOES §7.
        services.AddScoped<ITemplateRenderer, TemplateRenderer>();
        services.AddSingleton<ISendWindowCalculator, SendWindowCalculator>();
        services.AddScoped<DedupePolicy>();
        services.AddScoped<RecipientResolver>();
        services.AddScoped<InboundWebhookService>();
        services.AddSingleton<WebhookTenantKey>();

        // Ponte para clientes/OS (entidades de outros módulos): substituível por uma versão tipada.
        services.TryAddScoped<IMessagingLookup, MessagingSqlLookup>();

        // O despachante REAL vence o Noop da fundação, independentemente da ordem de registro.
        services.Replace(ServiceDescriptor.Scoped<INotificationDispatcher, NotificationDispatcher>());

        // O único remetente de WhatsApp do sistema.
        services.AddHostedService<OutboxWorker>();

        // Push no navegador para a EQUIPE, espelhando o canal Sino (ver `Services/Push`). A
        // configuração é Singleton como `ConfiguracaoDaAws`: é da plataforma, não do tenant. Sem par
        // VAPID no ambiente, o `PushWorker` não sai do lugar e nada aqui quebra.
        services.AddSingleton<ConfiguracaoDoWebPush>();
        services.AddScoped<IEnviadorDeWebPush, EnviadorDeWebPush>();
        services.AddHttpClient(EnviadorDeWebPush.HttpClientName, c => c.Timeout = EnviadorDeWebPush.Timeout);
        services.AddHostedService<PushWorker>();

        // Seed por tenant: as 58 regras do catálogo + os templates pt-BR (PLANO §4.1).
        SeedData.PorTenant.Add(SeedData.SeedMensagensAsync);

        return services;
    }
}
