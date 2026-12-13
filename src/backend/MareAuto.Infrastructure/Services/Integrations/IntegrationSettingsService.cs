using System.Text.Json;
using System.Text.Json.Nodes;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Integrations;

/// <summary>
/// Lê e grava <see cref="IntegrationSetting"/> para a tela (INTEGRACOES §0; API §16).
/// A regra que importa e é fácil de errar:
/// <list type="bullet">
/// <item><c>config</c> é mesclado campo a campo — chave ausente ou <c>null</c> não mexe, <c>""</c> limpa;</item>
/// <item><b>segredo em branco NÃO apaga o que está salvo</b> (é o campo que a tela mostra vazio);
///   só <c>limparSegredos:["token"]</c> apaga;</item>
/// <item>o valor do segredo nunca volta: o GET devolve <c>{configurado, final4}</c>.</item>
/// </list>
/// </summary>
public sealed class IntegrationSettingsService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly AppDbContext _db;
    private readonly IEncryptionService _cripto;
    private readonly IIntegrationSettingsReader _reader;

    public IntegrationSettingsService(AppDbContext db, IEncryptionService cripto, IIntegrationSettingsReader reader)
    {
        _db = db;
        _cripto = cripto;
        _reader = reader;
    }

    /// <summary>Visão para a tela: config pública + dicas de segredo, nunca o segredo.</summary>
    public sealed record Visao(
        string Provider,
        string Rotulo,
        string Hint,
        bool Enabled,
        JsonObject Config,
        IReadOnlyDictionary<string, SegredoResumo> Segredos,
        IntegrationStatus Status,
        string? StatusDetail,
        DateTime? LastCheckedAt,
        string? PairedNumber,
        DateTime? UnavailableUntil,
        bool Disponivel);

    public sealed record SegredoResumo(bool Configurado, string? Final4);

    /// <summary>Pedido do <c>PUT</c>. Campo ausente = não mexe (por isso tudo é anulável).</summary>
    public sealed record Pedido(
        bool? Enabled,
        JsonObject? Config,
        Dictionary<string, string?>? Segredos,
        IReadOnlyList<string>? LimparSegredos);

    // ───────────────────────── Leitura ─────────────────────────

    public async Task<IReadOnlyList<Visao>> ListarAsync(Guid tenantId, CancellationToken ct)
    {
        var linhas = await _db.IntegrationSettings.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.TenantId == tenantId)
            .ToListAsync(ct);

        var porProvider = linhas.ToDictionary(l => l.Provider, StringComparer.OrdinalIgnoreCase);

        // Sempre os 9 cards, na ordem da tela — provider sem linha aparece "Não configurada".
        // A lista vem do CATÁLOGO, não do banco: linha de provider que saiu do catálogo (`meta`,
        // `storage`, `email`) simplesmente não vira card, sem caso especial nenhum.
        return ProvedoresDeIntegracao.Todos
            .Select(p => Montar(p, porProvider.GetValueOrDefault(p.Provider)))
            .ToList();
    }

    public async Task<Visao?> ObterAsync(Guid tenantId, string provider, CancellationToken ct)
    {
        var info = ProvedoresDeIntegracao.Buscar(provider);
        if (info is null) return null;

        var linha = await _db.IntegrationSettings.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Provider == info.Provider, ct);

        return Montar(info, linha);
    }

    // ───────────────────────── Escrita ─────────────────────────

    /// <summary>
    /// Mescla o pedido na linha (criando se não existir) e devolve o que mudou, para o ActivityLog
    /// — sem nenhum valor de segredo, só o nome dos campos tocados.
    /// </summary>
    public async Task<(IntegrationSetting Linha, object Mudancas)> SalvarAsync(
        Guid tenantId, string provider, Pedido pedido, Guid? usuarioId, CancellationToken ct)
    {
        var info = ProvedoresDeIntegracao.Buscar(provider)
            ?? throw new ArgumentException($"Provedor desconhecido: {provider}", nameof(provider));

        var linha = await _db.IntegrationSettings.IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Provider == info.Provider, ct);

        if (linha is null)
        {
            linha = new IntegrationSetting { TenantId = tenantId, Provider = info.Provider, ConfigJson = "{}" };
            _db.IntegrationSettings.Add(linha);
        }

        var camposDeConfig = new List<string>();
        if (pedido.Config is not null)
        {
            var atual = Mesclar(linha.ConfigJson, pedido.Config, camposDeConfig);
            linha.ConfigJson = atual.ToJsonString(Json);
        }

        var segredosTocados = new List<string>();
        var segredosLimpos = new List<string>();
        if (pedido.Segredos is not null || pedido.LimparSegredos is { Count: > 0 })
            AplicarSegredos(linha, info, pedido, segredosTocados, segredosLimpos);

        if (pedido.Enabled is { } enabled) linha.Enabled = enabled;

        linha.UpdatedByUserId = usuarioId;
        linha.UpdatedAt = DateTime.UtcNow;

        // Mudou configuração: o status anterior não vale mais até o teste rodar.
        if (camposDeConfig.Count > 0 || segredosTocados.Count > 0 || segredosLimpos.Count > 0)
        {
            linha.Status = IntegrationStatus.Unknown;
            linha.StatusDetail = null;
            linha.UnavailableUntil = null;
        }

        var mudancas = new
        {
            enabled = pedido.Enabled,
            config = camposDeConfig,
            segredosAlterados = segredosTocados,   // só os nomes: o valor nunca entra no log
            segredosLimpos,
        };

        return (linha, mudancas);
    }

    /// <summary>Grava o resultado de um teste no status da linha (chamado após salvar e pelo worker).</summary>
    public async Task AtualizarStatusAsync(Guid tenantId, string provider, IntegrationStatus status,
        string? detalhe, string? numeroPareado, CancellationToken ct)
    {
        var linha = await _db.IntegrationSettings.IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Provider == provider, ct);
        if (linha is null) return;

        linha.Status = status;
        linha.StatusDetail = Cortar(detalhe, 300);
        linha.LastCheckedAt = DateTime.UtcNow;
        if (numeroPareado is not null) linha.PairedNumber = Cortar(numeroPareado, 13);

        await _db.SaveChangesAsync(ct);
        _reader.Invalidate(tenantId, provider);
    }

    public void InvalidarCache(Guid tenantId, string provider) => _reader.Invalidate(tenantId, provider);

    // ───────────────────────── Interno ─────────────────────────

    private Visao Montar(ProviderInfo info, IntegrationSetting? linha)
    {
        var config = linha is null ? new JsonObject() : LerObjeto(linha.ConfigJson);
        var dicas = linha?.SecretHints is null
            ? new JsonObject()
            : LerObjeto(linha.SecretHints);

        var segredos = new Dictionary<string, SegredoResumo>(StringComparer.OrdinalIgnoreCase);
        foreach (var campo in info.CamposSecretos)
        {
            var final4 = dicas[campo]?.GetValue<string>();
            segredos[campo] = new SegredoResumo(!string.IsNullOrEmpty(final4), final4);
        }

        return new Visao(
            info.Provider, info.Rotulo, info.Hint,
            linha?.Enabled ?? false,
            config,
            segredos,
            linha?.Status ?? IntegrationStatus.Unknown,
            linha?.StatusDetail,
            linha?.LastCheckedAt,
            linha?.PairedNumber,
            linha?.UnavailableUntil,
            info.Disponivel);
    }

    /// <summary>
    /// Mescla campo a campo. <c>null</c> explícito = não mexe (o front manda <c>null</c> para "deixe
    /// como está"); <c>""</c> grava string vazia (limpar o campo).
    /// </summary>
    public static JsonObject Mesclar(string? atualJson, JsonObject novo, List<string> camposTocados)
    {
        var atual = LerObjeto(atualJson);
        foreach (var (chave, valor) in novo)
        {
            if (valor is null) continue;                       // ausente/null: não mexe
            atual[chave] = valor.DeepClone();
            camposTocados.Add(chave);
        }
        return atual;
    }

    private void AplicarSegredos(IntegrationSetting linha, ProviderInfo info, Pedido pedido,
        List<string> tocados, List<string> limpos)
    {
        var claros = new JsonObject();
        if (!string.IsNullOrEmpty(linha.SecretsEncrypted) && _cripto.TryDecrypt(linha.SecretsEncrypted, out var json))
            claros = LerObjeto(json);

        if (pedido.Segredos is not null)
        {
            foreach (var (campo, valor) in pedido.Segredos)
            {
                if (!info.CamposSecretos.Contains(campo, StringComparer.OrdinalIgnoreCase)) continue;

                // Em branco NÃO apaga: a tela mostra o campo vazio porque o segredo nunca volta.
                if (string.IsNullOrWhiteSpace(valor)) continue;

                claros[campo] = valor.Trim();
                tocados.Add(campo);
            }
        }

        foreach (var campo in pedido.LimparSegredos ?? [])
        {
            if (!info.CamposSecretos.Contains(campo, StringComparer.OrdinalIgnoreCase)) continue;
            if (claros.Remove(campo)) limpos.Add(campo);
        }

        if (tocados.Count == 0 && limpos.Count == 0) return;

        var restantes = claros.Count > 0;
        linha.SecretsEncrypted = restantes ? _cripto.Encrypt(claros.ToJsonString(Json)) : null;
        linha.SecretHints = restantes ? Dicas(claros).ToJsonString(Json) : null;
    }

    /// <summary>Só os 4 últimos caracteres de cada segredo (API §16, <c>final4</c>).</summary>
    public static JsonObject Dicas(JsonObject segredos)
    {
        var dicas = new JsonObject();
        foreach (var (campo, valor) in segredos)
        {
            var texto = valor?.GetValue<string>();
            if (string.IsNullOrEmpty(texto)) continue;
            dicas[campo] = texto.Length <= 4 ? new string('•', texto.Length) : texto[^4..];
        }
        return dicas;
    }

    public static JsonObject LerObjeto(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new JsonObject();
        try { return JsonNode.Parse(json) as JsonObject ?? new JsonObject(); }
        catch (JsonException) { return new JsonObject(); }
    }

    private static string? Cortar(string? valor, int max) =>
        valor is null || valor.Length <= max ? valor : valor[..max];
}
