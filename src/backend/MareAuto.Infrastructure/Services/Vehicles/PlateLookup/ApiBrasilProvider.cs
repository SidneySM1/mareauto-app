using System.Net;
using System.Net.Http.Json;
using MareAuto.Domain.Abstractions;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Vehicles.PlateLookup;

/// <summary>
/// API Brasil (INTEGRACOES §3): <c>POST https://gateway.apibrasil.io/api/v2/vehicles/dados</c> com
/// <c>Authorization: Bearer</c> + header <c>DeviceToken</c> e corpo <c>{"placa":"ABC1D23"}</c>. A resposta
/// vem embrulhada em <c>response</c>; o parser desembrulha sozinho.
/// </summary>
public sealed class ApiBrasilProvider : IPlateLookupProvider
{
    public const string Url = "https://gateway.apibrasil.io/api/v2/vehicles/dados";
    public const string HttpClientName = "placa";

    private readonly IHttpClientFactory _http;
    private readonly ILogger<ApiBrasilProvider> _log;
    private readonly IIntegrationSettingsReader? _settings;

    public ApiBrasilProvider(IHttpClientFactory http, ILogger<ApiBrasilProvider> log, IIntegrationSettingsReader? settings = null)
    {
        _http = http;
        _log = log;
        _settings = settings;
    }

    public string Provider => PlateProviders.ApiBrasil;

    public bool IsConfigured(Guid tenantId) =>
        _settings is not null && _settings.IsConfigured(tenantId, IntegrationProviders.Plate);

    public async Task<PlateLookupOutcome> LookupAsync(Guid tenantId, string plate, CancellationToken ct)
    {
        if (_settings is null) return PlateLookupOutcome.NaoConfigurado();

        var snapshot = await _settings.GetAsync<PlateConfig, PlateSecrets>(tenantId, IntegrationProviders.Plate, ct);
        if (snapshot is null || !snapshot.Enabled || string.IsNullOrWhiteSpace(snapshot.Secrets.BearerToken))
            return PlateLookupOutcome.NaoConfigurado();

        try
        {
            var cliente = _http.CreateClient(HttpClientName);
            cliente.Timeout = TimeSpan.FromSeconds(Math.Clamp(snapshot.Config.TimeoutSegundos, 3, 30));

            using var pedido = new HttpRequestMessage(HttpMethod.Post, Url)
            {
                Content = JsonContent.Create(new { placa = plate }),
            };
            pedido.Headers.TryAddWithoutValidation("Authorization", $"Bearer {snapshot.Secrets.BearerToken}");
            if (!string.IsNullOrWhiteSpace(snapshot.Secrets.DeviceToken))
                pedido.Headers.TryAddWithoutValidation("DeviceToken", snapshot.Secrets.DeviceToken);

            using var resposta = await cliente.SendAsync(pedido, ct);
            if (resposta.StatusCode is HttpStatusCode.NotFound) return PlateLookupOutcome.NaoEncontrado();
            if (resposta.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return PlateLookupOutcome.Indisponivel("Credenciais da API Brasil inválidas. Confira em Integrações.");
            if (!resposta.IsSuccessStatusCode)
                return PlateLookupOutcome.Indisponivel($"A API Brasil respondeu {(int)resposta.StatusCode}.");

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
            _log.LogWarning(ex, "Consulta de placa pela API Brasil falhou para o tenant {Tenant}.", tenantId);
            return PlateLookupOutcome.Indisponivel("A consulta de placa não respondeu. Preencha pela FIPE.");
        }
    }
}
