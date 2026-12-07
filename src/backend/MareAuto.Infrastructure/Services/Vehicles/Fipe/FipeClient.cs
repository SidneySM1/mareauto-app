using System.Net;
using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Enums;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Vehicles.Fipe;

/// <summary>
/// Tabela FIPE pela Parallelum v2 (contratos medidos em APIS-EXTERNAS §1):
/// <c>/{tipo}/brands</c> → <c>/brands/{b}/models</c> → <c>/models/{m}/years</c> → <c>/years/{y}</c>,
/// com <c>tipo</c> = <c>cars</c> | <c>motorcycles</c>. Cache em memória 24 h por rota (há limite de taxa
/// não documentado). O preço vem como texto ("R$ 66.084,00") e sai decimal.
///
/// Decisões que vêm do que foi MEDIDO:
/// • a rota por código FIPE (<c>/cars/{codeFipe}/years</c>) não respondeu — não é usada;
/// • <c>{"error":"recurso não encontrado…"}</c> é "não encontrado", não falha: devolve lista vazia/null;
/// • BrasilAPI entra só como reserva de MARCAS (preço e tabelas estavam instáveis).
/// </summary>
public sealed class FipeClient : IFipeClient
{
    public const string BaseUrl = "https://parallelum.com.br/fipe/api/v2";
    public const string ReservaMarcasUrl = "https://brasilapi.com.br/api/fipe/marcas/v1";
    public const string HttpClientName = "fipe";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IHttpClientFactory _http;
    private readonly IMemoryCache _cache;
    private readonly ILogger<FipeClient> _log;
    private readonly IIntegrationSettingsReader? _settings;
    private readonly ICurrentTenant? _tenant;

    /// <summary>Token e validade do cache desta requisição; lido uma vez por instância (o cliente é por escopo).</summary>
    private Ajustes? _ajustes;

    public FipeClient(
        IHttpClientFactory http,
        IMemoryCache cache,
        ILogger<FipeClient> log,
        IIntegrationSettingsReader? settings = null,
        ICurrentTenant? tenant = null)
    {
        _http = http;
        _cache = cache;
        _log = log;
        _settings = settings;
        _tenant = tenant;
    }

    /// <summary>
    /// A FIPE não exige chave (INTEGRACOES §4): está sempre disponível. O leitor de configuração só
    /// serve para o <c>cacheHoras</c>/token opcional, então a ausência da linha não desliga nada.
    /// </summary>
    public bool IsConfigured(Guid tenantId) => true;

    public async Task<IReadOnlyList<FipeBrand>> GetBrandsAsync(VehicleCategory category, CancellationToken ct)
    {
        var tipo = FipePrecos.Tipo(category);
        var marcas = await ObterAsync<List<CodigoNome>>($"/{tipo}/brands", ct);
        if (marcas is { Count: > 0 })
            return marcas.Select(m => new FipeBrand(m.Code ?? string.Empty, m.Name ?? string.Empty)).ToList();

        // Reserva: só marcas, e só de carro (a BrasilAPI não tem moto).
        if (category != VehicleCategory.Motorcycle)
        {
            var reserva = await ObterAsync<List<BrasilApiMarca>>("/carros", ct, baseUrl: ReservaMarcasUrl, chaveCache: "brasilapi:marcas:carros");
            if (reserva is { Count: > 0 })
            {
                _log.LogWarning("FIPE Parallelum sem resposta para marcas; usando a reserva BrasilAPI.");
                return reserva.Select(m => new FipeBrand(m.Valor ?? string.Empty, m.Nome ?? string.Empty)).ToList();
            }
        }
        return [];
    }

    public async Task<IReadOnlyList<FipeModel>> GetModelsAsync(VehicleCategory category, string brandCode, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(brandCode)) return [];
        var modelos = await ObterAsync<List<CodigoNome>>($"/{FipePrecos.Tipo(category)}/brands/{Caminho(brandCode)}/models", ct);
        return modelos?.Select(m => new FipeModel(m.Code ?? string.Empty, m.Name ?? string.Empty)).ToList() ?? [];
    }

    public async Task<IReadOnlyList<FipeYear>> GetYearsAsync(VehicleCategory category, string brandCode, string modelCode, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(brandCode) || string.IsNullOrWhiteSpace(modelCode)) return [];
        var anos = await ObterAsync<List<CodigoNome>>(
            $"/{FipePrecos.Tipo(category)}/brands/{Caminho(brandCode)}/models/{Caminho(modelCode)}/years", ct);
        return anos?.Select(a => new FipeYear(a.Code ?? string.Empty, a.Name ?? string.Empty)).ToList() ?? [];
    }

    public async Task<FipeVehicle?> GetVehicleAsync(VehicleCategory category, string brandCode, string modelCode, string yearCode, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(brandCode) || string.IsNullOrWhiteSpace(modelCode) || string.IsNullOrWhiteSpace(yearCode)) return null;

        var bruto = await ObterAsync<VeiculoFipe>(
            $"/{FipePrecos.Tipo(category)}/brands/{Caminho(brandCode)}/models/{Caminho(modelCode)}/years/{Caminho(yearCode)}", ct);
        if (bruto is null || string.IsNullOrWhiteSpace(bruto.Model)) return null;

        return new FipeVehicle(
            BrandCode: brandCode,
            BrandName: bruto.Brand ?? string.Empty,
            ModelCode: modelCode,
            ModelName: bruto.Model,
            ModelFamily: ModelFamily.Derivar(bruto.Model),
            YearCode: yearCode,
            ModelYear: bruto.ModelYear ?? FipePrecos.AnoDoCodigo(yearCode),
            Fuel: FipePrecos.Combustivel(bruto.Fuel),
            FuelAcronym: bruto.FuelAcronym,
            Price: FipePrecos.Converter(bruto.Price),
            CodeFipe: bruto.CodeFipe,
            ReferenceMonth: bruto.ReferenceMonth);
    }

    /// <summary>
    /// Casamento por nome quando a placa trouxe marca/modelo mas não o código FIPE (INTEGRACOES §4):
    /// marca por igualdade sem acento (ou contém), modelo por Jaro-Winkler ≥ 0,85 nos 2 primeiros tokens,
    /// ano por <paramref name="modelYear"/>. Sem candidato bom o bastante → <c>null</c>.
    /// </summary>
    public async Task<FipeVehicle?> MatchByNameAsync(VehicleCategory category, string brand, string model, int? modelYear, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(brand) || string.IsNullOrWhiteSpace(model)) return null;

        var marcas = await GetBrandsAsync(category, ct);
        var marca = EscolherMarca(marcas, brand);
        if (marca is null) return null;

        var modelos = await GetModelsAsync(category, marca.Code, ct);
        if (modelos.Count == 0) return null;

        var alvo = DoisPrimeirosTokens(model);
        FipeModel? escolhido = null;
        var melhorScore = 0d;
        foreach (var m in modelos)
        {
            var score = Similaridade.JaroWinkler(alvo, DoisPrimeirosTokens(m.Name));
            if (score > melhorScore) { melhorScore = score; escolhido = m; }
        }
        if (escolhido is null || melhorScore < 0.85) return null;

        var anos = await GetYearsAsync(category, marca.Code, escolhido.Code, ct);
        if (anos.Count == 0) return null;

        var ano = (modelYear is null
            ? anos[0]
            : anos.FirstOrDefault(a => FipePrecos.AnoDoCodigo(a.Code) == modelYear) ?? anos[0]);

        return await GetVehicleAsync(category, marca.Code, escolhido.Code, ano.Code, ct);
    }

    public static FipeBrand? EscolherMarca(IReadOnlyList<FipeBrand> marcas, string brand)
    {
        var alvo = ModelFamily.SemAcento(brand).Trim();
        if (alvo.Length == 0) return null;

        // "VW - VolksWagen" / "GM - Chevrolet": compara também a parte depois do hífen.
        string Limpar(string n)
        {
            var s = ModelFamily.SemAcento(n);
            var hifen = s.IndexOf(" - ", StringComparison.Ordinal);
            return (hifen >= 0 ? s[(hifen + 3)..] : s).Trim();
        }

        return marcas.FirstOrDefault(m => Limpar(m.Name) == alvo)
            ?? marcas.FirstOrDefault(m => ModelFamily.SemAcento(m.Name).Contains(alvo, StringComparison.Ordinal))
            ?? marcas.FirstOrDefault(m => alvo.Contains(Limpar(m.Name), StringComparison.Ordinal) && Limpar(m.Name).Length >= 3);
    }

    private static string DoisPrimeirosTokens(string? nome)
    {
        var tokens = ModelFamily.SemAcento(nome).Split([' ', '/', '.', '-'], StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', tokens.Take(2));
    }

    // ───────────────────────── HTTP + cache ─────────────────────────

    private static string Caminho(string valor) => Uri.EscapeDataString(valor.Trim());

    private async Task<T?> ObterAsync<T>(string rota, CancellationToken ct, string? baseUrl = null, string? chaveCache = null)
        where T : class
    {
        var chave = chaveCache ?? $"fipe:{baseUrl ?? BaseUrl}{rota}";
        if (_cache.TryGetValue<T>(chave, out var guardado)) return guardado;
        // Cache negativo curto: 404 "recurso não encontrado" não deve virar uma chamada por clique.
        if (_cache.TryGetValue<bool>("vazio:" + chave, out _)) return null;

        var ajustes = await AjustesAsync(ct);

        T? resultado = null;
        try
        {
            var cliente = _http.CreateClient(HttpClientName);
            using var pedido = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl ?? BaseUrl}{rota}");
            // Plano pago do Parallelum: o token levanta o limite de taxa. Só vai para a Parallelum —
            // mandá-lo na BrasilAPI seria vazar segredo para um terceiro que não o pediu.
            if (ajustes.Token is { } token && (baseUrl ?? BaseUrl) == BaseUrl)
                pedido.Headers.TryAddWithoutValidation("X-Subscription-Token", token);

            using var resposta = await cliente.SendAsync(pedido, ct);

            if (resposta.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest)
            {
                _cache.Set("vazio:" + chave, true, TimeSpan.FromMinutes(10));
                return null;
            }
            if (!resposta.IsSuccessStatusCode)
            {
                if (resposta.StatusCode == HttpStatusCode.TooManyRequests)
                    _log.LogWarning(
                        "FIPE {Rota} recusou por limite de taxa (429){Dica}.",
                        rota,
                        ajustes.Token is null ? " — sem token de assinatura do Parallelum" : "");
                else
                    _log.LogWarning("FIPE {Rota} respondeu {Status}.", rota, (int)resposta.StatusCode);
                return null;
            }

            var corpo = await resposta.Content.ReadAsStringAsync(ct);
            // "Não encontrado" às vezes chega com 200 e corpo {"error":"recurso não encontrado…"}
            // (APIS-EXTERNAS §1). É ausência de dado, não falha: cacheia vazio por 10 min.
            if (EhCorpoDeErro(corpo))
            {
                _cache.Set("vazio:" + chave, true, TimeSpan.FromMinutes(10));
                return null;
            }

            resultado = JsonSerializer.Deserialize<T>(corpo, Json);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Nada bloqueia o cadastro: sem FIPE o front cai em marca/modelo livres (INTEGRACOES §4).
            _log.LogWarning(ex, "FIPE {Rota} indisponível.", rota);
            return null;
        }

        if (resultado is not null) _cache.Set(chave, resultado, ajustes.Validade);
        return resultado;
    }

    private static readonly TimeSpan Validade = TimeSpan.FromHours(24);

    /// <summary>O que a tela de Integrações grava e este cliente obedece.</summary>
    private readonly record struct Ajustes(string? Token, TimeSpan Validade);

    /// <summary>
    /// Lê <c>subscriptionToken</c> e <c>cacheHoras</c> da linha de integração do tenant. Sem linha,
    /// sem leitor ou fora de requisição (worker), vale o padrão: a FIPE funciona sem chave.
    /// </summary>
    private async Task<Ajustes> AjustesAsync(CancellationToken ct)
    {
        if (_ajustes is { } pronto) return pronto;

        var ajustes = new Ajustes(null, Validade);
        if (_settings is not null && _tenant?.TenantId is { } tenantId)
        {
            try
            {
                var snapshot = await _settings.GetAsync<FipeConfig, FipeSecrets>(tenantId, IntegrationProviders.Fipe, ct);
                if (snapshot is not null)
                {
                    var token = snapshot.Secrets.SubscriptionToken?.Trim();
                    // Teto de 30 dias: a tabela muda uma vez por mês, e "cacheHoras = 99999" na tela
                    // viraria preço velho para sempre sem ninguém entender por quê.
                    var horas = Math.Clamp(snapshot.Config.CacheHoras, 1, 720);
                    ajustes = new Ajustes(string.IsNullOrEmpty(token) ? null : token, TimeSpan.FromHours(horas));
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Configuração ilegível não pode derrubar a consulta: segue no padrão.
                _log.LogWarning(ex, "Não deu para ler a configuração da FIPE do tenant {TenantId}.", tenantId);
            }
        }

        _ajustes = ajustes;
        return ajustes;
    }

    /// <summary>Objeto JSON com a chave <c>error</c> e nada de útil (nem <c>model</c>, nem lista).</summary>
    public static bool EhCorpoDeErro(string? corpo)
    {
        if (string.IsNullOrWhiteSpace(corpo)) return true;
        var t = corpo.TrimStart();
        if (!t.StartsWith('{')) return false;
        return corpo.Contains("\"error\"", StringComparison.OrdinalIgnoreCase)
               && !corpo.Contains("\"model\"", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Esvazia o cache de FIPE (<c>POST /api/integracoes/fipe/limpar-cache</c>).</summary>
    public int LimparCache()
    {
        // IMemoryCache não enumera chaves; Compact(1.0) remove tudo, que é o efeito pedido pela tela.
        if (_cache is MemoryCache mc)
        {
            var antes = mc.Count;
            mc.Compact(1.0);
            return antes;
        }
        return 0;
    }

    /// <summary>Itens e mês de referência para <c>GET /api/integracoes/fipe/status</c>.</summary>
    public async Task<(string? MesReferencia, int Itens)> StatusAsync(CancellationToken ct)
    {
        var referencias = await ObterAsync<List<Referencia>>("/references", ct);
        var itens = _cache is MemoryCache mc ? mc.Count : 0;
        return (referencias?.FirstOrDefault()?.Month, itens);
    }

    private sealed record CodigoNome(string? Code, string? Name);
    private sealed record BrasilApiMarca(string? Nome, string? Valor);
    private sealed record Referencia(string? Code, string? Month);

    private sealed record VeiculoFipe(
        int? VehicleType,
        string? Price,
        string? Brand,
        string? Model,
        int? ModelYear,
        string? Fuel,
        string? CodeFipe,
        string? ReferenceMonth,
        string? FuelAcronym);
}
