using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace MareAuto.Infrastructure.Services.Integrations;

/// <summary>
/// <see cref="IIntegrationSettingsReader"/> (INTEGRACOES §0): lê a linha de <c>IntegrationSetting</c>,
/// decifra os segredos **dentro da Infrastructure** e guarda o resultado 60 s no
/// <see cref="IMemoryCache"/> — o <c>OutboxWorker</c> e o Radar consultam a cada mensagem, não dá
/// para ir ao banco toda vez. O <c>PUT</c> chama <see cref="Invalidate"/>.
///
/// A leitura ignora o filtro global de tenant e recorta na mão pelo <c>tenantId</c> recebido:
/// workers rodam sem tenant no <c>CurrentTenant</c> e precisam ler a configuração de cada oficina.
/// </summary>
public sealed class IntegrationSettingsReader : IIntegrationSettingsReader
{
    /// <summary>Curto de propósito: o usuário salva na tela e espera ver o efeito no próximo clique.</summary>
    public static readonly TimeSpan Validade = TimeSpan.FromSeconds(60);

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
    };

    private readonly AppDbContext _db;
    private readonly IEncryptionService _cripto;
    private readonly IMemoryCache _cache;

    public IntegrationSettingsReader(AppDbContext db, IEncryptionService cripto, IMemoryCache cache)
    {
        _db = db;
        _cripto = cripto;
        _cache = cache;
    }

    /// <summary>O que fica no cache: já decifrado, pronto para desserializar em qualquer par de tipos.</summary>
    internal sealed record Entrada(
        bool Enabled,
        string ConfigJson,
        string SecretsJson,
        IntegrationStatus Status,
        string? StatusDetail,
        DateTime? UnavailableUntil,
        string? PairedNumber)
    {
        public static readonly Entrada Ausente = new(false, "{}", "{}", IntegrationStatus.Unknown, null, null, null);
    }

    private static string Chave(Guid tenantId, string provider) => $"integracao:{tenantId:N}:{provider.ToLowerInvariant()}";

    public async Task<IntegrationSnapshot<TConfig, TSecrets>?> GetAsync<TConfig, TSecrets>(
        Guid tenantId, string provider, CancellationToken ct)
        where TConfig : class, new()
        where TSecrets : class, new()
    {
        var entrada = await CarregarAsync(tenantId, provider, ct);
        if (entrada is null) return null;
        return Montar<TConfig, TSecrets>(entrada);
    }

    public bool IsConfigured(Guid tenantId, string provider)
    {
        var entrada = _cache.Get<Entrada>(Chave(tenantId, provider));
        // Sem cache (primeira chamada do processo) vale uma leitura bloqueante: não há
        // SynchronizationContext no ASP.NET Core, e a alternativa seria um IsConfigured async
        // que contamina IUazapiClient/IKyLlmClient inteiros.
        entrada ??= CarregarAsync(tenantId, provider, CancellationToken.None).GetAwaiter().GetResult();
        if (entrada is null || !entrada.Enabled) return false;
        if (entrada.UnavailableUntil is { } ate && ate > DateTime.UtcNow) return false;
        return CamposObrigatoriosOk(provider, entrada);
    }

    public void Invalidate(Guid tenantId, string provider) => _cache.Remove(Chave(tenantId, provider));

    // ───────────────────────── Interno ─────────────────────────

    internal async Task<Entrada?> CarregarAsync(Guid tenantId, string provider, CancellationToken ct)
    {
        var chave = Chave(tenantId, provider);
        if (_cache.TryGetValue<Entrada>(chave, out var emCache))
            return ReferenceEquals(emCache, Entrada.Ausente) ? null : emCache;

        var linha = await _db.IntegrationSettings.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.Provider == provider)
            .Select(s => new
            {
                s.Enabled, s.ConfigJson, s.SecretsEncrypted, s.Status, s.StatusDetail,
                s.UnavailableUntil, s.PairedNumber,
            })
            .FirstOrDefaultAsync(ct);

        if (linha is null)
        {
            // Guarda a ausência também: senão cada mensagem do worker vira uma consulta.
            _cache.Set(chave, Entrada.Ausente, Validade);
            return null;
        }

        var segredos = "{}";
        if (!string.IsNullOrEmpty(linha.SecretsEncrypted) && _cripto.TryDecrypt(linha.SecretsEncrypted, out var claro))
            segredos = claro;

        var entrada = new Entrada(
            linha.Enabled,
            string.IsNullOrWhiteSpace(linha.ConfigJson) ? "{}" : linha.ConfigJson,
            segredos,
            linha.Status,
            linha.StatusDetail,
            linha.UnavailableUntil,
            linha.PairedNumber);

        _cache.Set(chave, entrada, Validade);
        return entrada;
    }

    internal static IntegrationSnapshot<TConfig, TSecrets> Montar<TConfig, TSecrets>(Entrada e)
        where TConfig : class, new()
        where TSecrets : class, new() =>
        new(e.Enabled,
            Desserializar<TConfig>(e.ConfigJson),
            Desserializar<TSecrets>(e.SecretsJson),
            e.Status,
            e.StatusDetail,
            e.UnavailableUntil);

    /// <summary>JSON corrompido ou de uma versão anterior nunca lança: volta no padrão do tipo.</summary>
    internal static T Desserializar<T>(string? json) where T : class, new()
    {
        if (string.IsNullOrWhiteSpace(json)) return new T();
        try { return JsonSerializer.Deserialize<T>(json, Json) ?? new T(); }
        catch (JsonException) { return new T(); }
    }

    /// <summary>
    /// Campos sem os quais o provedor não funciona (INTEGRACOES §1–§10). É o que separa
    /// "ligado na tela" de "realmente dá para chamar".
    /// </summary>
    internal static bool CamposObrigatoriosOk(string provider, Entrada e)
    {
        var cfg = Ler(e.ConfigJson);
        var sec = Ler(e.SecretsJson);

        return provider.ToLowerInvariant() switch
        {
            IntegrationProviders.Uazapi => Tem(cfg, "baseUrl") && Tem(sec, "token"),

            // A Meta não aparece aqui: a WhatsApp Cloud API é configuração de PLATAFORMA (lida do
            // ambiente pela `ConfiguracaoDaMeta`), não tem linha em `integration_settings` e não
            // tem card na tela. Quem pergunta se dá para enviar por ela é `ConfiguracaoDaMeta.Configurado`.
            IntegrationProviders.KyLlm => Tem(sec, "apiKey"),
            IntegrationProviders.Plate => Texto(cfg, "provedor") is { } p && !p.Equals("none", StringComparison.OrdinalIgnoreCase)
                                          && (Tem(sec, "token") || Tem(sec, "bearerToken")),
            IntegrationProviders.Fipe => true,
            IntegrationProviders.Images => true,
            // O PIX tem três configurações possíveis, e cada uma exige o seu (INTEGRACOES §7): o BR
            // Code estático precisa de chave/nome/cidade; Asaas e Stripe precisam da chave de API,
            // e não da chave PIX — quem recebe é a conta do provedor.
            IntegrationProviders.Pix => (Texto(cfg, "provedor") ?? "estatico").ToLowerInvariant() switch
            {
                "asaas" => Tem(sec, "asaasApiKey"),
                "stripe" => Tem(sec, "stripeSecretKey"),
                _ => Tem(cfg, "chave") && Tem(cfg, "nomeRecebedor") && Tem(cfg, "cidade"),
            },
            IntegrationProviders.Webhooks => Tem(cfg, "url"),

            // `storage` e `email` também não aparecem aqui, e desde 13/12/2026 pelo mesmo motivo
            // da Meta: armazenamento de arquivos e e-mail são configuração de PLATAFORMA, lidos do
            // ambiente (seção `Storage` e a seção de e-mail do servidor), não de uma linha por
            // oficina. Quem responde "dá para gravar arquivo?" é o próprio `IFileStorage` que o
            // contêiner montou.
            //
            // Banco antigo pode ainda ter a linha gravada (a migration `IntegracoesDaPlataforma`
            // apaga, mas uma base que não migrou ainda a tem). Cair no `_ => false` é o que se
            // quer: provider desconhecido devolve "não configurado" em vez de lançar.
            _ => false, // fiscal e webpush (cards "em breve") e qualquer linha órfã de versão anterior.
        };
    }

    private static Dictionary<string, JsonElement> Ler(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json, Json)
                   ?? new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        }
        catch (JsonException)
        {
            return new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private static string? Texto(Dictionary<string, JsonElement> d, string chave)
    {
        foreach (var (k, v) in d)
            if (string.Equals(k, chave, StringComparison.OrdinalIgnoreCase))
                return v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString();
        return null;
    }

    private static bool Tem(Dictionary<string, JsonElement> d, string chave) =>
        !string.IsNullOrWhiteSpace(Texto(d, chave));
}
