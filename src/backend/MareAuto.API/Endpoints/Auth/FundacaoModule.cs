using System.Text.Json.Serialization;
using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Aws;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Email;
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
        // Armazenamento de arquivos: a escolha é do AMBIENTE e vive em UM lugar
        // (`ArmazenamentoDoAmbiente.Escolher`). Com credencial e bucket da AWS, S3; sem, disco
        // local. Está na fundação, e não no módulo `integracoes`, porque deixou de ser configuração
        // de oficina: o bucket é da plataforma. Antes a fundação registrava o disco e o módulo
        // `integracoes` SUBSTITUÍA o registro quando `Storage:Provider=S3` — duas linhas em arquivos
        // diferentes decidindo a mesma coisa, pela ordem das chamadas em Program.cs.
        // TryAdd: a mesma configuração serve o SES (e-mail), e quem registra primeiro basta.
        services.TryAddSingleton<ConfiguracaoDaAws>();
        services.AddSingleton<IFileStorage>(sp => ArmazenamentoDoAmbiente.Escolher(
            sp.GetRequiredService<ConfiguracaoDaAws>(), cfg,
            sp.GetRequiredService<IHttpClientFactory>(), sp.GetService<IHostEnvironment>()));

        // Diz no log do arranque qual armazenamento ganhou, e avisa do volume quando é o disco.
        services.AddHostedService<AvisoDeArmazenamento>();

        // E-mail: SES, fixo na plataforma, mesma `ConfiguracaoDaAws` do S3 (é o mesmo usuário IAM).
        // Fica na FUNDAÇÃO e não num módulo de produto porque os dois únicos e-mails do sistema são
        // de ACESSO: recuperação de senha (`/api/auth`) e convite de equipe (`/api/equipe`). Sem
        // `Aws:SesFrom`, o enviador se declara não configurado e a entrega cai no link no log —
        // nunca em exceção, que derrubaria quem só clicou em "esqueci minha senha".
        services.AddHttpClient(EnviadorDeEmailDaAws.HttpClientName, c => c.Timeout = EnviadorDeEmailDaAws.Timeout);
        services.AddSingleton<IEnviadorDeEmail, EnviadorDeEmailDaAws>();
        services.AddSingleton<EntregaDeAcessoPorEmail>();

        services.AddScoped<IActivityLogger, ActivityLogger>();
        services.AddScoped<INumberSequence, NumberSequenceService>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        // O módulo `mensagens` registra o NotificationDispatcher real ANTES de AddFundacao ganhar; TryAdd respeita.
        services.TryAddScoped<INotificationDispatcher, NoopNotificationDispatcher>();

        services.AddHostedService<SchedulerWorker>();
        return services;
    }
}
