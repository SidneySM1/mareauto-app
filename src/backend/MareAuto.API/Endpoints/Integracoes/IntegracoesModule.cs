using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Ai;
using MareAuto.Infrastructure.Services.Integrations;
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
        services.AddHttpClient(AsaasPixChargeProvider.HttpClientName, c =>
        {
            c.Timeout = TimeSpan.FromSeconds(20);
            c.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        });
        services.AddHttpClient(StripePixChargeProvider.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddHttpClient("wikipedia-teste", c => c.Timeout = TimeSpan.FromSeconds(8));

        // ── Leitura de configuração e serviços da tela ──────────────────────
        services.AddScoped<IIntegrationSettingsReader, IntegrationSettingsReader>();
        services.AddScoped<IntegrationSettingsService>();
        services.AddScoped<IntegrationTester>();

        // ── WhatsApp: uazapi é a ÚNICA implementação da v1 (PLANO §6 decisão 55) ──
        services.AddScoped<IUazapiClient, UazapiClient>();
        services.AddScoped<IWhatsAppSender, UazapiWhatsAppSender>();

        // ── IA ──────────────────────────────────────────────────────────────
        services.AddSingleton<IAiCallLogger, AiCallLogger>();
        services.AddScoped<IKyLlmClient, KyLlmClient>();

        // ── PIX ─────────────────────────────────────────────────────────────
        services.AddSingleton<IPixPayloadBuilder, PixPayloadBuilder>();

        // Intermediários de PIX (INTEGRACOES §7): os dois ficam registrados sempre, e quem decide
        // qual vale é a configuração da oficina — `IsConfigured` de cada um confere o `provedor`.
        // Por escopo, não singleton: resolvem IIntegrationSettingsReader, que tem escopo.
        services.AddScoped<IPixChargeProvider, AsaasPixChargeProvider>();
        services.AddScoped<IPixChargeProvider, StripePixChargeProvider>();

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
