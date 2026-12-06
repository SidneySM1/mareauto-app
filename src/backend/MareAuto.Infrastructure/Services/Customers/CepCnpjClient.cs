using System.Net;
using System.Text.Json;
using MareAuto.Domain.Common;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Customers;

/// <summary>Endereço devolvido pelo ViaCEP (API §4, <c>GET /api/clientes/cep/{cep}</c>).</summary>
public sealed record EnderecoCep(string Cep, string? Logradouro, string? Bairro, string? Cidade, string? Uf, string? Complemento);

/// <summary>Cadastro devolvido pela BrasilAPI (API §4, <c>GET /api/clientes/cnpj/{cnpj}</c>).</summary>
public sealed record CadastroCnpj(
    string Cnpj,
    string RazaoSocial,
    string? Fantasia,
    string? Telefone,
    string? Email,
    string? Logradouro,
    string? Numero,
    string? Complemento,
    string? Bairro,
    string? Cidade,
    string? Uf,
    string? Cep);

/// <summary>
/// Preenchimento automático de endereço (ViaCEP) e de dados de PJ (BrasilAPI). É CONVENIÊNCIA:
/// timeout curto, cache em memória e falha silenciosa (<c>null</c>) — provedor fora do ar nunca
/// impede o cadastro do cliente, que só precisa de nome + telefone (RN-01). Sem card em Integrações
/// (PLANO §6 item 40): não há chave para configurar.
/// </summary>
public interface ICepCnpjClient
{
    Task<EnderecoCep?> BuscarCepAsync(string cep, CancellationToken ct);
    Task<CadastroCnpj?> BuscarCnpjAsync(string cnpj, CancellationToken ct);
}

public sealed class CepCnpjClient : ICepCnpjClient
{
    public const string HttpClientName = "clientes-cep-cnpj";
    public const string ViaCepUrl = "https://viacep.com.br/ws/{0}/json/";
    public const string BrasilApiCnpjUrl = "https://brasilapi.com.br/api/cnpj/v1/{0}";

    private static readonly TimeSpan CacheCep = TimeSpan.FromDays(30);      // CEP praticamente não muda
    private static readonly TimeSpan CacheCnpj = TimeSpan.FromHours(12);
    private static readonly TimeSpan CacheNegativo = TimeSpan.FromMinutes(10);

    private readonly IHttpClientFactory _http;
    private readonly IMemoryCache _cache;
    private readonly ILogger<CepCnpjClient> _log;

    public CepCnpjClient(IHttpClientFactory http, IMemoryCache cache, ILogger<CepCnpjClient> log)
    {
        _http = http;
        _cache = cache;
        _log = log;
    }

    public async Task<EnderecoCep?> BuscarCepAsync(string cep, CancellationToken ct)
    {
        var digitos = Telefone.SoDigitos(cep ?? string.Empty);
        if (digitos.Length != 8) return null;

        var chave = $"cep:{digitos}";
        if (_cache.TryGetValue<EnderecoCep?>(chave, out var guardado)) return guardado;

        var json = await GetJsonAsync(string.Format(ViaCepUrl, digitos), ct);
        EnderecoCep? resultado = null;
        if (json is not null)
        {
            var raiz = json.RootElement;
            // ViaCEP responde 200 com `{"erro": true}` para CEP inexistente.
            var erro = raiz.TryGetProperty("erro", out var e) &&
                       (e.ValueKind == JsonValueKind.True || (e.ValueKind == JsonValueKind.String && e.GetString() == "true"));
            if (!erro)
                resultado = new EnderecoCep(
                    digitos,
                    Texto(raiz, "logradouro"),
                    Texto(raiz, "bairro"),
                    Texto(raiz, "localidade"),
                    Texto(raiz, "uf"),
                    Texto(raiz, "complemento"));
            json.Dispose();
        }

        _cache.Set(chave, resultado, resultado is null ? CacheNegativo : CacheCep);
        return resultado;
    }

    public async Task<CadastroCnpj?> BuscarCnpjAsync(string cnpj, CancellationToken ct)
    {
        var normalizado = Documentos.NormalizarCnpj(cnpj);
        if (normalizado is null) return null;

        var chave = $"cnpj:{normalizado}";
        if (_cache.TryGetValue<CadastroCnpj?>(chave, out var guardado)) return guardado;

        var json = await GetJsonAsync(string.Format(BrasilApiCnpjUrl, normalizado), ct);
        CadastroCnpj? resultado = null;
        if (json is not null)
        {
            var r = json.RootElement;
            var razao = Texto(r, "razao_social");
            if (!string.IsNullOrWhiteSpace(razao))
                resultado = new CadastroCnpj(
                    normalizado,
                    razao!,
                    Texto(r, "nome_fantasia"),
                    TelefoneDaBrasilApi(r),
                    Texto(r, "email"),
                    Texto(r, "logradouro"),
                    Texto(r, "numero"),
                    Texto(r, "complemento"),
                    Texto(r, "bairro"),
                    Texto(r, "municipio"),
                    Texto(r, "uf"),
                    Telefone.SoDigitos(Texto(r, "cep") ?? string.Empty) is { Length: 8 } cep ? cep : null);
            json.Dispose();
        }

        _cache.Set(chave, resultado, resultado is null ? CacheNegativo : CacheCnpj);
        return resultado;
    }

    /// <summary>GET com timeout curto; qualquer falha devolve <c>null</c> (e só um aviso no log).</summary>
    private async Task<JsonDocument?> GetJsonAsync(string url, CancellationToken ct)
    {
        try
        {
            var cliente = _http.CreateClient(HttpClientName);
            using var resposta = await cliente.GetAsync(url, ct);
            if (resposta.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest) return null;
            if (!resposta.IsSuccessStatusCode)
            {
                _log.LogDebug("Consulta externa {Url} respondeu {Status}.", url, (int)resposta.StatusCode);
                return null;
            }
            await using var stream = await resposta.Content.ReadAsStreamAsync(ct);
            return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // Preenchimento é conveniência: nunca propaga erro para o cadastro.
            _log.LogDebug(ex, "Consulta externa {Url} falhou; seguindo sem preenchimento.", url);
            return null;
        }
    }

    private static string? Texto(JsonElement objeto, string propriedade) =>
        objeto.TryGetProperty(propriedade, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString())
            ? v.GetString()!.Trim()
            : null;

    /// <summary>A BrasilAPI manda DDD e número em campos separados (<c>ddd_telefone_1</c> já vem juntos).</summary>
    private static string? TelefoneDaBrasilApi(JsonElement r) =>
        Telefone.Normalizar(Texto(r, "ddd_telefone_1") ?? Texto(r, "ddd_telefone_2"));
}
