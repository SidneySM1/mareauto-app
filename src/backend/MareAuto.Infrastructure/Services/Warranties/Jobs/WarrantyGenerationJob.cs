using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Warranties.Jobs;

/// <summary>
/// REDE DE SEGURANÇA da garantia nos dois momentos em que ela depende da OS (GAR-01 e GAR-02):
/// <list type="number">
///   <item><b>entrega</b> — OS <c>Delivered</c> sem nenhuma <c>ServiceWarranty</c> ainda: gera
///   (RN-27);</item>
///   <item><b>retorno em garantia</b> — OS <c>Origin=Warranty</c> cuja garantia original ainda não
///   aponta para ela: registra o acionamento e publica <c>warranty.claimed</c> (RN-28).</item>
/// </list>
///
/// POR QUE UM JOB E NÃO SÓ A CHAMADA NA ENTREGA: os dois gatilhos estão em arquivos do módulo
/// <c>os</c> (<c>DeliveryService.ConcluirAsync</c> e a Nova entrada com <c>garantiaOsId</c>), que este
/// módulo não edita (PLANO §3), e a fundação não despacha evento de domínio para handler no processo
/// — o <c>IUnitOfWork</c> só entrega ao <c>INotificationDispatcher</c>. Com a chamada ligada pelo
/// integrador o job não encontra nada para fazer (as consultas abaixo voltam vazias); sem ela, a
/// garantia nasce em até um tick. Nos dois casos o resultado é o mesmo, e é idempotente.
///
/// A janela é curta de propósito: uma OS entregue há mais de <see cref="JanelaDeDias"/> dias sem
/// garantia não vai ganhar uma (o orçamento não tinha item garantível), e reavaliá-la para sempre
/// seria consulta a cada tick sem resultado.
/// </summary>
public sealed class WarrantyGenerationJob : IScheduledJob
{
    /// <summary>Quanto tempo para trás o job olha. Com tick de 5 min, sobra folga para qualquer fila.</summary>
    public const int JanelaDeDias = 7;

    /// <summary>Teto de OS por execução.</summary>
    public const int TetoPorExecucao = 50;

    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IWarrantyService _garantias;
    private readonly ILogger<WarrantyGenerationJob> _log;

    public WarrantyGenerationJob(AppDbContext db, IUnitOfWork uow, IWarrantyService garantias,
        ILogger<WarrantyGenerationJob> log)
    {
        _db = db;
        _uow = uow;
        _garantias = garantias;
        _log = log;
    }

    public string Key => "warranty.generation";

    public TimeSpan Interval => TimeSpan.FromMinutes(5);

    public async Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct)
    {
        var desde = DateTime.UtcNow.AddDays(-JanelaDeDias);

        var geradas = await GerarDasEntregasAsync(tenantId, desde, ct);
        var acionadas = await RegistrarRetornosAsync(tenantId, desde, ct);

        if (geradas == 0 && acionadas == 0) return;

        await _uow.CommitAsync(ct);
        _log.LogInformation("Garantia: {Geradas} garantia(s) gerada(s) e {Acionadas} acionamento(s) registrado(s) no tenant {TenantId}.",
            geradas, acionadas, tenantId);
    }

    /// <summary>OS entregues na janela que ainda não têm nenhuma garantia.</summary>
    private async Task<int> GerarDasEntregasAsync(Guid tenantId, DateTime desde, CancellationToken ct)
    {
        var osIds = await _db.ServiceOrders
            .Where(o => o.TenantId == tenantId
                        && o.Status == ServiceOrderStatus.Delivered
                        && o.DeliveredAt != null
                        && o.DeliveredAt >= desde
                        && !_db.ServiceWarranties.Any(g => g.TenantId == tenantId && g.ServiceOrderId == o.Id))
            .OrderByDescending(o => o.DeliveredAt)
            .Take(TetoPorExecucao)
            .Select(o => o.Id)
            .ToListAsync(ct);

        var total = 0;
        foreach (var osId in osIds)
        {
            var criadas = await _garantias.GerarDaEntregaAsync(tenantId, osId, atorId: null, atorNome: "Sistema", ct);
            total += criadas.Count;
        }
        return total;
    }

    /// <summary>
    /// OS de retorno cuja garantia original ainda está vigente e sem vínculo. A consulta é precisa
    /// justamente para que, depois de registrado, o retorno saia da fila e não volte a cada tick.
    /// </summary>
    private async Task<int> RegistrarRetornosAsync(Guid tenantId, DateTime desde, CancellationToken ct)
    {
        var retornos = await _db.ServiceOrders
            .Where(o => o.TenantId == tenantId && o.WarrantyOfServiceOrderId != null && o.CreatedAt >= desde)
            .OrderByDescending(o => o.CreatedAt)
            .Take(TetoPorExecucao)
            .Select(o => new { o.Id, Original = o.WarrantyOfServiceOrderId!.Value })
            .ToListAsync(ct);
        if (retornos.Count == 0) return 0;

        var originais = retornos.Select(r => r.Original).Distinct().ToList();
        var comGarantiaPendente = await _db.ServiceWarranties.AsNoTracking()
            .Where(g => g.TenantId == tenantId
                        && originais.Contains(g.ServiceOrderId)
                        && g.Status == WarrantyStatus.Active
                        && g.ClaimedInServiceOrderId == null)
            .Select(g => g.ServiceOrderId)
            .Distinct()
            .ToListAsync(ct);
        if (comGarantiaPendente.Count == 0) return 0;

        var total = 0;
        foreach (var retorno in retornos.Where(r => comGarantiaPendente.Contains(r.Original)))
        {
            var (garantias, erro) = await _garantias.RegistrarRetornoAsync(
                tenantId, retorno.Id, garantiaIds: null, atorId: null, atorNome: "Sistema", ct);

            // Erro aqui é informação, não falha: pode não haver garantia acionável (todas vencidas).
            if (erro is not null)
            {
                _log.LogDebug("Retorno em garantia da OS {OsId} não registrado: {Motivo}", retorno.Id, erro.Mensagem);
                continue;
            }
            total += garantias.Count;
        }
        return total;
    }
}
