using MareAuto.Domain.Abstractions;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Warranties.Jobs;

/// <summary>
/// Situação da garantia que o TEMPO (e a OS de retorno) decide, não a pessoa:
/// <list type="bullet">
///   <item><c>Active</c> → <c>Expired</c> quando venceu por data ou por km, o que vier primeiro
///   (RN-27). O km vem do odômetro atual do veículo, então uma garantia pode expirar na visita
///   seguinte do cliente, sem passar do prazo;</item>
///   <item><c>Active</c> → <c>Claimed</c> quando a OS de retorno ligada a ela foi ENTREGUE (RN-28).
///   O módulo <c>os</c> já faz isso na própria T26 (<c>OsBridge.MarcarGarantiasAcionadasAsync</c>),
///   mas por SQL que degrada em silêncio — aqui é a rede de segurança.</item>
/// </list>
///
/// NÃO é o dono de <c>warranty.expiring</c>: esse evento (aviso ao cliente 15 dias antes) é do módulo
/// <c>lembretes</c>, que lê <c>IWarrantyService.AVencerAsync</c> (NOTIFICACOES §7). Aqui não se
/// publica evento nenhum — expirar é consequência, não notícia.
///
/// De 6 em 6 horas: o que muda é data e km, e nada depende de reagir no minuto.
/// </summary>
public sealed class WarrantyExpirationJob : IScheduledJob
{
    private readonly IUnitOfWork _uow;
    private readonly IWarrantyService _garantias;
    private readonly ILogger<WarrantyExpirationJob> _log;

    public WarrantyExpirationJob(IUnitOfWork uow, IWarrantyService garantias, ILogger<WarrantyExpirationJob> log)
    {
        _uow = uow;
        _garantias = garantias;
        _log = log;
    }

    public string Key => "warranty.expiration";

    public TimeSpan Interval => TimeSpan.FromHours(6);

    public async Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct)
    {
        // Data LOCAL da oficina: "venceu hoje" é o hoje de quem atende, não o UTC.
        var hoje = DateOnly.FromDateTime(localNow);

        var expiradas = await _garantias.ExpirarVencidasAsync(tenantId, hoje, ct);
        var acionadas = await _garantias.ConcluirAcionamentosAsync(tenantId, ct);

        if (expiradas == 0 && acionadas == 0) return;

        await _uow.CommitAsync(ct);
        _log.LogInformation("Garantia: {Expiradas} expirada(s) e {Acionadas} marcada(s) como acionada(s) no tenant {TenantId}.",
            expiradas, acionadas, tenantId);
    }
}
