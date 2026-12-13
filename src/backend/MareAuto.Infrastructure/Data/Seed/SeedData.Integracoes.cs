using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Integrations;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data.Seed;

/// <summary>
/// Seed do módulo <c>integracoes</c> (PLANO §4.1): **as 9 linhas de <c>IntegrationSetting</c>
/// vazias em todo provisionamento**, para a tela ter os 9 cards sem nenhum caso especial de
/// "linha não existe", e no tenant demo a chave de teste do KyLLM (<c>kyllm_test_demo</c>, que não
/// gasta crédito) com a uazapi vazia.
///
/// Nove, e não onze: <c>storage</c> e <c>email</c> saíram do catálogo em 13/12/2026 por serem
/// configuração de plataforma (ver <c>ProvedoresDeIntegracao</c>). O número vem do catálogo, então
/// este arquivo não precisa saber disso — mas quem contar linha no banco precisa.
///
/// Idempotente: roda a cada arranque com <c>Seed:Demo=true</c> e só acrescenta o que falta.
/// </summary>
public static partial class SeedData
{
    private static readonly JsonSerializerOptions JsonIntegracoes = new(JsonSerializerDefaults.Web);

    /// <summary>Registrado em <c>AddIntegracoes()</c> nas listas <c>PorTenant</c> e <c>Demo</c>.</summary>
    public static async Task SeedIntegracoesAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var existentes = await db.IntegrationSettings.IgnoreQueryFilters()
            .Where(s => s.TenantId == tenantId)
            .Select(s => s.Provider)
            .ToListAsync(ct);

        var faltando = ProvedoresDeIntegracao.Todos
            .Where(p => !existentes.Contains(p.Provider, StringComparer.OrdinalIgnoreCase))
            .ToList();

        if (faltando.Count == 0) return;

        foreach (var p in faltando)
        {
            db.IntegrationSettings.Add(new IntegrationSetting
            {
                TenantId = tenantId,
                Provider = p.Provider,
                // FIPE e imagens nascem ligados: funcionam sem chave e sem custo (INTEGRACOES §4–5).
                // O armazenamento também nascia ligado; hoje ele não é card nenhum — é a plataforma
                // que diz onde o arquivo mora, e não há toggle a ligar.
                Enabled = p.Provider is IntegrationProviders.Fipe or IntegrationProviders.Images,
                ConfigJson = ConfiguracaoPadrao(p.Provider),
                Status = IntegrationStatus.Unknown,
            });
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Demo: KyLLM com <c>kyllm_test_demo</c> (resposta fixa, sem consumir crédito) para o botão
    /// Testar e o Radar funcionarem na primeira abertura; uazapi fica vazio de propósito —
    /// não existe número de WhatsApp de demonstração.
    /// </summary>
    public static async Task SeedIntegracoesDemoAsync(AppDbContext db, Guid tenantId,
        IEncryptionService? cripto, CancellationToken ct)
    {
        await SeedIntegracoesAsync(db, tenantId, ct);

        var kyllm = await db.IntegrationSettings.IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Provider == IntegrationProviders.KyLlm, ct);
        if (kyllm is null || !string.IsNullOrEmpty(kyllm.SecretsEncrypted)) return;

        // Sem serviço de cifra (design-time): deixa o card vazio em vez de gravar segredo em claro.
        if (cripto is null) return;

        kyllm.Enabled = true;
        kyllm.SecretsEncrypted = cripto.Encrypt("""{"apiKey":"kyllm_test_demo"}""");
        kyllm.SecretHints = """{"apiKey":"demo"}""";
        kyllm.Status = IntegrationStatus.Unknown;
        kyllm.StatusDetail = "Chave de teste: respostas fixas, sem consumir crédito.";

        var pix = await db.IntegrationSettings.IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Provider == IntegrationProviders.Pix, ct);
        if (pix is not null && pix.ConfigJson is null or "{}" or "")
        {
            pix.Enabled = true;
            pix.ConfigJson = JsonSerializer.Serialize(new PixConfig
            {
                Chave = SeedData.DemoEmail,
                NomeRecebedor = "MARE AUTO DEMO",
                Cidade = "FORTALEZA",
            }, JsonIntegracoes);
        }

        await db.SaveChangesAsync(ct);
    }

    private static string ConfiguracaoPadrao(string provider) => provider switch
    {
        IntegrationProviders.Uazapi => JsonSerializer.Serialize(new UazapiConfig(), JsonIntegracoes),
        IntegrationProviders.KyLlm => JsonSerializer.Serialize(new KyLlmConfig { BaseUrl = KyLlmConfig.BaseUrlPadrao }, JsonIntegracoes),
        IntegrationProviders.Plate => JsonSerializer.Serialize(new PlateConfig(), JsonIntegracoes),
        IntegrationProviders.Fipe => JsonSerializer.Serialize(new FipeConfig(), JsonIntegracoes),
        IntegrationProviders.Images => JsonSerializer.Serialize(new ImagesConfig(), JsonIntegracoes),
        IntegrationProviders.Pix => JsonSerializer.Serialize(new PixConfig(), JsonIntegracoes),
        IntegrationProviders.Webhooks => JsonSerializer.Serialize(new WebhooksConfig(), JsonIntegracoes),
        _ => "{}",
    };
}
