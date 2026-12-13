using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Ai;
using MareAuto.Infrastructure.Services.Integrations;
using MareAuto.Infrastructure.Services.Messaging;
using MareAuto.Infrastructure.Services.Meta;
using MareAuto.Infrastructure.Services.Payments;
using MareAuto.Infrastructure.Services.Security;
using MareAuto.Infrastructure.Services.Storage;
using MareAuto.Infrastructure.Services.Uazapi;
using MareAuto.Infrastructure.Workers;
using Microsoft.Extensions.Hosting;

namespace MareAuto.API.Endpoints.Integracoes;

/// <summary>
/// Registro de DI do módulo <c>integracoes</c> (PLANO §3). O integrador chama
/// <c>services.AddIntegracoes()</c> em <c>Program.cs</c> — depois de <c>AddFundacao</c>, porque a
/// escolha de armazenamento (S3) substitui de propósito o <c>LocalFileStorage</c> da fundação
/// quando <c>Storage:Provider=S3</c> está configurado.
///
/// Clientes HTTP nomeados com os timeouts de INTEGRACOES §11 e
/// <c>AllowAutoRedirect=false</c> em tudo que leva URL informada pelo usuário (NF-05).
/// </summary>
public static class IntegracoesModule
{
    /// <summary>
    /// <paramref name="cfg"/> é opcional só para manter a assinatura sem argumentos exigida pelo
    /// PLANO; passe <c>builder.Configuration</c> para o seed demo gravar a chave de teste do KyLLM.
    /// </summary>
    public static IServiceCollection AddIntegracoes(this IServiceCollection services, IConfiguration? cfg = null)
    {
        // ── Clientes HTTP por provedor ──────────────────────────────────────
        services.AddHttpClient(UazapiClient.HttpClientName, c => c.Timeout = UazapiClient.Timeout)
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
            .ConfigureHttpClient(c => c.DefaultRequestHeaders.UserAgent.ParseAdd("MareAuto/1.0"));

        // O timeout real da IA é por caso de uso (CancellationToken); aqui é só o teto absoluto.
        services.AddHttpClient(KyLlmClient.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(90))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
            .ConfigureHttpClient(c => c.DefaultRequestHeaders.UserAgent.ParseAdd("MareAuto/1.0"));

        services.AddHttpClient(S3FileStorage.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddHttpClient("fipe-teste", c => c.Timeout = TimeSpan.FromSeconds(10));

        // Intermediários de PIX: 20 s porque criar cobrança é interativo (alguém no balcão espera),
        // e mais que isso a recepção já desistiu e recebeu de outra forma.
        services.AddHttpClient(AsaasChargeProvider.HttpClientName, c =>
        {
            c.Timeout = TimeSpan.FromSeconds(20);
            c.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        });
        services.AddHttpClient(StripeChargeProvider.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddHttpClient("wikipedia-teste", c => c.Timeout = TimeSpan.FromSeconds(8));

        // ── Leitura de configuração e serviços da tela ──────────────────────
        services.AddScoped<IIntegrationSettingsReader, IntegrationSettingsReader>();
        services.AddScoped<IntegrationSettingsService>();
        services.AddScoped<IntegrationTester>();

        // ── WhatsApp: DOIS provedores, e cada um faz uma coisa ──────────────
        //
        // A Cloud API da Meta manda para o CLIENTE, com template aprovado. A uazapi (sessão)
        // responde pelo GRUPO da oficina e pelos avisos de equipe, porque a Cloud API **não
        // envia para grupo** — não é redundância, é a única que atende aquele canal.
        //
        // A diferença de ESCOPO entre as duas: a uazapi é configurada por tenant na tela de
        // Integrações (a sessão e o grupo são de cada oficina), e a Meta é configuração de
        // PLATAFORMA — um número, um app, os templates aprovados uma vez, lidos do ambiente pela
        // `ConfiguracaoDaMeta`. Por isso ela é Singleton e não tem card na tela.
        //
        // A ORDEM AQUI É CARREGADA DE SENTIDO, e é o tipo de coisa que não dá erro quando está
        // errada. Com duas implementações registradas, `GetRequiredService<IWhatsAppSender>()`
        // devolve a ÚLTIMA. Vários chamadores ainda pedem assim — o worker de saúde da
        // integração, o testador, o Radar e os endpoints de Integrações — e todos eles querem
        // falar de SESSÃO: estado do pareamento, lista de grupos, QR code. Se a Meta ficasse por
        // último, a tela de Integrações passaria a perguntar o estado da sessão para quem não
        // tem sessão, e a lista de grupos voltaria vazia sem nenhum erro.
        //
        // Quem precisa escolher de verdade usa o `RoteadorDeWhatsApp`, que recebe
        // `IEnumerable<IWhatsAppSender>` e decide pelo público da mensagem.
        services.AddHttpClient(MetaCloudClient.HttpClientName, c => c.Timeout = MetaCloudClient.Timeout)
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
            .ConfigureHttpClient(c => c.DefaultRequestHeaders.UserAgent.ParseAdd("MareAuto/1.0"));

        services.AddSingleton<ConfiguracaoDaMeta>();
        services.AddScoped<MetaCloudClient>();
        services.AddScoped<IWhatsAppSender, MetaWhatsAppSender>();

        services.AddScoped<IUazapiClient, UazapiClient>();
        services.AddScoped<IWhatsAppSender, UazapiWhatsAppSender>();   // por último: é o padrão de quem pede um só

        services.AddScoped<RoteadorDeWhatsApp>();

        // ── IA ──────────────────────────────────────────────────────────────
        services.AddSingleton<IAiCallLogger, AiCallLogger>();
        services.AddScoped<IKyLlmClient, KyLlmClient>();

        // ── PIX ─────────────────────────────────────────────────────────────
        services.AddSingleton<IPixPayloadBuilder, PixPayloadBuilder>();

        // Intermediários de PIX (INTEGRACOES §7): os dois ficam registrados sempre, e quem decide
        // qual vale é a configuração da oficina — `IsConfigured` de cada um confere o `provedor`.
        // Por escopo, não singleton: resolvem IIntegrationSettingsReader, que tem escopo.
        services.AddScoped<IPaymentChargeProvider, AsaasChargeProvider>();
        services.AddScoped<IPaymentChargeProvider, StripeChargeProvider>();

        // ── Armazenamento ───────────────────────────────────────────────────
        // A fundação registra LocalFileStorage. Só substituímos quando o ambiente pede S3 e tem
        // tudo preenchido: sem isso, nada muda (e o upload não para por configuração incompleta).
        services.AddSingleton<IFileStorage>(sp =>
        {
            var cfg = sp.GetRequiredService<IConfiguration>();
            var s3 = S3FileStorage.DaConfiguracao(cfg, sp.GetRequiredService<IHttpClientFactory>());
            return s3 ?? (IFileStorage)new LocalFileStorage(cfg, sp.GetService<IHostEnvironment>());
        });

        // ── Worker de saúde (INT-08) ────────────────────────────────────────
        services.AddHostedService<IntegrationHealthWorker>();

        // ── Seed: as 11 linhas em todo provisionamento; chave de teste no demo ──
        SeedData.PorTenant.Add(SeedData.SeedIntegracoesAsync);
        var cripto = cfg is null ? null : new EncryptionService(cfg);
        SeedData.Demo.Add((db, tenantId, ct) => SeedData.SeedIntegracoesDemoAsync(db, tenantId, cripto, ct));

        return services;
    }
}
