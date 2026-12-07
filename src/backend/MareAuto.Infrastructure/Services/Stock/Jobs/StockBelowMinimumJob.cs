using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Stock.Jobs;

/// <summary>
/// Estoque mínimo (EST-02): publica <c>stock.below_minimum</c> para cada peça cujo saldo DISPONÍVEL
/// está abaixo do mínimo cadastrado. Vai para o sino do Estoquista/Gerente e para o grupo da oficina
/// (NOTIFICACOES §3).
///
/// ── TRÊS DECISÕES QUE ESTE JOB CARREGA ──────────────────────────────────────
///
/// <b>1. Job, e não gatilho no movimento.</b> Avisar na hora da baixa parece melhor e é pior: numa
/// manhã de troca de óleo a mesma peça cruza o mínimo seis vezes (baixa, devolução, baixa…), e o
/// dedupe do despachante é por peça com janela de 24 h — o primeiro aviso engoliria os outros cinco
/// e a oficina acharia que o sistema não avisa. O job varre o estado ATUAL: quem está abaixo hoje
/// aparece hoje, uma vez.
///
/// <b>2. O dedupe NÃO é daqui.</b> A regra semeada é 1440 min por peça, e a chave do despachante é
/// <c>{tenant}|{evento}|{entidade}:{id}|{destino}|{canal}</c> (NOTIFICACOES §5). Por isso o evento
/// aponta para <c>Part</c>/<c>partId</c>: rodar de hora em hora é inofensivo, e a janela cuida do
/// resto. Repetir a guarda aqui daria duas verdades para a mesma regra.
///
/// <b>3. Intervalo de 1 h, não de 24 h.</b> O <c>SchedulerWorker</c> guarda a última execução EM
/// MEMÓRIA: com 24 h, reiniciar o processo (deploy, queda) rodaria tudo de novo e, pior, um processo
/// que reinicia todo dia às 8h nunca completaria 24 h e o aviso nunca sairia. Com 1 h + dedupe de
/// 24 h no despachante, o aviso sai uma vez por dia por peça, aconteça o que acontecer com o
/// processo.
///
/// Módulo desligado (<c>StockEnabled=false</c>) → não faz nada. Uma oficina que não usa estoque não
/// quer ser avisada do mínimo de peças que ela não controla.
/// </summary>
public sealed class StockBelowMinimumJob : IScheduledJob
{
    /// <summary>
    /// Teto de peças avisadas por execução. Uma oficina que acabou de cadastrar o catálogo com
    /// mínimo em tudo e saldo zero geraria centenas de avisos de uma vez — o sino viraria inútil
    /// justamente no dia em que mais importa. As demais entram nas execuções seguintes.
    /// </summary>
    public const int TetoPorExecucao = 25;

    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IStockService _estoque;
    private readonly ILogger<StockBelowMinimumJob> _log;

    public StockBelowMinimumJob(AppDbContext db, IUnitOfWork uow, IStockService estoque,
        ILogger<StockBelowMinimumJob> log)
    {
        _db = db;
        _uow = uow;
        _estoque = estoque;
        _log = log;
    }

    public string Key => "stock.below_minimum";

    public TimeSpan Interval => TimeSpan.FromHours(1);

    public async Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct)
    {
        var ligado = await _db.TenantSettings.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.TenantId == tenantId)
            .Select(s => s.StockEnabled)
            .FirstOrDefaultAsync(ct);
        if (!ligado) return;

        var pecas = await _estoque.AbaixoDoMinimoAsync(tenantId, ct);
        if (pecas.Count == 0) return;

        // Mais crítico primeiro: quem está mais longe do mínimo entra no teto desta execução.
        var alvo = pecas
            .OrderBy(p => p.SaldoDisponivel - (p.MinStockQuantity ?? 0m))
            .Take(TetoPorExecucao)
            .ToList();

        foreach (var peca in alvo)
            _db.AddEvent(new StockBelowMinimumEvent(peca));

        await _uow.CommitAsync(ct);

        _log.LogInformation(
            "Estoque: {Avisadas} de {Total} peça(s) abaixo do mínimo no tenant {TenantId}.",
            alvo.Count, pecas.Count, tenantId);
    }
}
