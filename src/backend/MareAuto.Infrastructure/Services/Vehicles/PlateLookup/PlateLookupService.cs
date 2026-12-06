using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Vehicles.PlateLookup;

/// <summary>
/// Orquestra a consulta de placa: escolhe o provedor do tenant pela configuração
/// (<c>IntegrationSetting(provider="plate").ConfigJson.provedor</c>), usa o cache de 30 dias em
/// <see cref="VehicleLookupCache"/> (os provedores são PAGOS por consulta) e guarda o <c>RawJson</c>
/// íntegro para reprocessar sem pagar de novo.
///
/// Sem provedor configurado devolve <see cref="PlateLookupStatus.NotConfigured"/>: o endpoint responde
/// 204 e o front segue para o FIPE manual. Isto NUNCA bloqueia a entrada do veículo.
/// </summary>
public sealed class PlateLookupService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly AppDbContext _db;
    private readonly IEnumerable<IPlateLookupProvider> _provedores;
    private readonly IFipeClient _fipe;
    private readonly ILogger<PlateLookupService> _log;
    private readonly IIntegrationSettingsReader? _settings;

    public PlateLookupService(
        AppDbContext db,
        IEnumerable<IPlateLookupProvider> provedores,
        IFipeClient fipe,
        ILogger<PlateLookupService> log,
        IIntegrationSettingsReader? settings = null)
    {
        _db = db;
        _provedores = provedores;
        _fipe = fipe;
        _log = log;
        _settings = settings;
    }

    public sealed record Resultado(PlateLookupStatus Status, VehicleLookupResult? Valor, string? Erro, bool DoCache)
    {
        public static Resultado De(PlateLookupOutcome o, bool doCache = false) => new(o.Status, o.Result, o.Error, doCache);
    }

    /// <summary>Nome do provedor ativo no tenant (<c>none</c> quando não há configuração).</summary>
    public async Task<string> ProvedorAtivoAsync(Guid tenantId, CancellationToken ct)
    {
        if (_settings is null) return PlateProviders.None;
        var snapshot = await _settings.GetAsync<PlateConfig, PlateSecrets>(tenantId, IntegrationProviders.Plate, ct);
        if (snapshot is null || !snapshot.Enabled) return PlateProviders.None;
        var nome = (snapshot.Config.Provedor ?? PlateProviders.None).Trim().ToLowerInvariant();
        return string.IsNullOrEmpty(nome) ? PlateProviders.None : nome;
    }

    /// <summary>
    /// Consulta a placa (normalizada antes). <paramref name="ignorarCache"/> força ir ao provedor
    /// (botão "Testar" da tela de Integrações).
    /// </summary>
    public async Task<Resultado> ConsultarAsync(Guid tenantId, string placaBruta, bool ignorarCache = false, CancellationToken ct = default)
    {
        var placa = Placa.Normalizar(placaBruta);
        if (placa is null)
        {
            // Placa estrangeira/livre: sem formato conhecido não há provedor que responda.
            placa = new string((placaBruta ?? string.Empty).Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
            if (placa.Length is 0 or > 10) return new Resultado(PlateLookupStatus.NotFound, null, null, false);
        }

        if (!ignorarCache)
        {
            var guardado = await _db.VehicleLookupCache.AsNoTracking().FirstOrDefaultAsync(c => c.Plate == placa, ct);
            if (guardado is not null && !guardado.Expirado(DateTime.UtcNow))
            {
                var valor = Desserializar(guardado);
                if (valor is not null) return new Resultado(PlateLookupStatus.Found, valor, null, true);
            }
        }

        var nome = await ProvedorAtivoAsync(tenantId, ct);
        if (nome == PlateProviders.None) return Resultado.De(PlateLookupOutcome.NaoConfigurado());

        var provedor = _provedores.FirstOrDefault(p => p.Provider == nome);
        if (provedor is null)
        {
            _log.LogWarning("Provedor de placa '{Nome}' configurado mas não registrado.", nome);
            return Resultado.De(PlateLookupOutcome.NaoConfigurado());
        }

        var saida = await provedor.LookupAsync(tenantId, placa, ct);
        if (saida.Status != PlateLookupStatus.Found || saida.Result is null) return Resultado.De(saida);

        var completo = await CompletarComFipeAsync(saida.Result, ct);
        await GravarCacheAsync(tenantId, placa, provedor.Provider, completo, ct);
        return new Resultado(PlateLookupStatus.Found, completo, null, false);
    }

    /// <summary>
    /// Quando o provedor não trouxe o código FIPE, tenta casar por nome na FIPE (INTEGRACOES §4) para a
    /// cascata do wizard já abrir no modelo certo. Falhar aqui não invalida o resultado da placa.
    /// </summary>
    private async Task<VehicleLookupResult> CompletarComFipeAsync(VehicleLookupResult r, CancellationToken ct)
    {
        if (r.FipeCode is not null || r.Brand is null || r.Model is null) return r;

        try
        {
            var categoria = Domain.Enums.VehicleCategory.Car;
            var casado = await _fipe.MatchByNameAsync(categoria, r.Brand, r.Model, r.ModelYear, ct);
            if (casado is null) return r;

            return r with
            {
                FipeCode = casado.CodeFipe,
                FipeModelName = casado.ModelName,
                FipePrice = casado.Price,
                FipeReferenceMonth = casado.ReferenceMonth,
                ModelFamily = string.IsNullOrWhiteSpace(r.ModelFamily) ? casado.ModelFamily : r.ModelFamily,
                Confidence = LookupConfidence.Medium,
            };
        }
        catch (Exception ex)
        {
            _log.LogDebug(ex, "Casamento FIPE por nome falhou; mantendo o resultado da placa.");
            return r;
        }
    }

    private async Task GravarCacheAsync(Guid tenantId, string placa, string provider, VehicleLookupResult r, CancellationToken ct)
    {
        var agora = DateTime.UtcNow;
        var linha = await _db.VehicleLookupCache.FirstOrDefaultAsync(c => c.Plate == placa, ct);
        if (linha is null)
        {
            linha = new VehicleLookupCache { TenantId = tenantId, Plate = placa };
            _db.VehicleLookupCache.Add(linha);
        }
        linha.Provider = provider;
        linha.ResultJson = JsonSerializer.Serialize(r, Json);
        linha.RawJson = string.IsNullOrWhiteSpace(r.RawJson) ? "{}" : r.RawJson;
        linha.FetchedAt = agora;
        linha.ExpiresAt = agora.Add(VehicleLookupCache.Validade);

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            // Duas consultas simultâneas da mesma placa: o cache é otimização, não pode derrubar a resposta.
            _log.LogDebug(ex, "Cache de consulta de placa não gravado (concorrência).");
            _db.Entry(linha).State = EntityState.Detached;
        }
    }

    private VehicleLookupResult? Desserializar(VehicleLookupCache c)
    {
        try
        {
            return JsonSerializer.Deserialize<VehicleLookupResult>(c.ResultJson, Json);
        }
        catch (JsonException ex)
        {
            // Formato antigo: o RawJson íntegro permite reprocessar com o parser atual.
            _log.LogInformation(ex, "Cache de placa em formato antigo; reprocessando o RawJson.");
            return PlateLookupParser.Converter(c.Plate, c.Provider, c.RawJson);
        }
    }

    /// <summary>Mascara o que não deve aparecer na tela de Integrações (token na URL, documentos).</summary>
    public static string MascararRaw(string? rawJson, int maxChars = 4000)
    {
        if (string.IsNullOrWhiteSpace(rawJson)) return "{}";
        var texto = rawJson.Length <= maxChars ? rawJson : rawJson[..maxChars] + "…";
        return texto;
    }
}
