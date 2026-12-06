using MareAuto.Domain.Abstractions;

namespace MareAuto.Infrastructure.Services.Vehicles.PlateLookup;

/// <summary>
/// Provedor padrão: NÃO consulta nada e responde "sem provedor" (INTEGRACOES §3). Existe para que a
/// oficina sem contrato de consulta de placa funcione igual — o front recebe <c>204</c> e segue para a
/// cascata FIPE manual com o chip "Preencher manualmente". A entrada do veículo nunca depende disto.
/// </summary>
public sealed class NoneProvider : IPlateLookupProvider
{
    public string Provider => PlateProviders.None;

    public bool IsConfigured(Guid tenantId) => false;

    public Task<PlateLookupOutcome> LookupAsync(Guid tenantId, string plate, CancellationToken ct) =>
        Task.FromResult(PlateLookupOutcome.NaoConfigurado());
}
