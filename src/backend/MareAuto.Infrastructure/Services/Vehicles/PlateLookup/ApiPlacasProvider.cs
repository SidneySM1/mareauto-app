using System.Net;
using MareAuto.Domain.Abstractions;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Vehicles.PlateLookup;

/// <summary>
/// API Placas (INTEGRACOES §3): <c>GET https://wdapi2.com.br/consulta/{PLACA}/{token}</c>. O token vai
/// NA URL (é assim que o provedor funciona), por isso nunca entra em log. Contrato não testado aqui
/// (exige chave paga) — o parser é tolerante de propósito (<see cref="PlateLookupParser"/>).
/// </summary>
public sealed class ApiPlacasProvider : IPlateLookupProvider
{
    public const string BaseUrl = "https://wdapi2.com.br/consulta";
    public const string HttpClientName = "placa";

    private readonly IHttpClientFactory _http;
    private readonly ILogger<ApiPlacasProvider> _log;
    private readonly IIntegrationSettingsReader? _settings;

    public ApiPlacasProvider(IHttpClientFactory http, ILogger<ApiPlacasProvider> log, IIntegrationSettingsReader? settings = null)
    {
        _http = http;
        _log = log;
        _settings = settings;
    }

    public string Provider => PlateProviders.ApiPlacas;

    public bool IsConfigured(Guid tenantId) =>
        _settings is not null && _settings.IsConfigured(tenantId, IntegrationProviders.Plate);

    public async Task<PlateLookupOutcome> LookupAsync(Guid tenantId, string plate, CancellationToken ct)
    {
        if (_settings is null) return PlateLookupOutcome.NaoConfigurado();

        var snapshot = await _settings.GetAsync<PlateConfig, PlateSecrets>(tenantId, IntegrationProviders.Plate, ct);
        var token = snapshot?.Secrets.Token;
        if (snapshot is null || !snapshot.Enabled || string.IsNullOrWhiteSpace(token))
            return PlateLookupOutcome.NaoConfigurado();

        try
        {
            var cliente = _http.CreateClient(HttpClientName);
            cliente.Timeout = TimeSpan.FromSeconds(Math.Clamp(snapshot.Config.TimeoutSegundos, 3, 30));

            using var resposta = await cliente.GetAsync($"{BaseUrl}/{Uri.EscapeDataString(plate)}/{Uri.EscapeDataString(token)}", ct);
            if (resposta.StatusCode is HttpStatusCode.NotFound) return PlateLookupOutcome.NaoEncontrado();
            if (resposta.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return PlateLookupOutcome.Indisponivel("Token da API Placas inválido ou sem saldo. Confira em Integrações.");
            if (!resposta.IsSuccessStatusCode)
                return PlateLookupOutcome.Indisponivel($"A API Placas respondeu {(int)resposta.StatusCode}.");

            var corpo = await resposta.Content.ReadAsStringAsync(ct);
            var resultado = PlateLookupParser.Converter(plate, Provider, corpo);
            return resultado is null ? PlateLookupOutcome.NaoEncontrado() : PlateLookupOutcome.Encontrado(resultado);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Sem a placa do token no log.
            _log.LogWarning(ex, "Consulta de placa pela API Placas falhou para o tenant {Tenant}.", tenantId);
            return PlateLookupOutcome.Indisponivel("A consulta de placa não respondeu. Preencha pela FIPE.");
        }
    }
}
