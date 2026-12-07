using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.ServiceOrders;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Radar.Jobs;

/// <summary>
/// Cancelamento automático do atendimento que nunca foi atendido (RAD-06): OS do Radar parada em
/// <c>Contact</c> por <c>RadarContactAutoCancelDays</c> (30) é cancelada com motivo
/// <c>sem_retorno</c> — a transição T06, aplicada pelo SISTEMA.
///
/// Por que cancelar em vez de deixar quieto: a OS em <c>Contact</c> bloqueia o veículo no Radar
/// (exclusão 1 de §5.1) e aparece como trabalho em aberto nos relatórios. Um mês sem resposta é a
/// resposta; manter a OS viva esconde a verdade do pátio e impede o veículo de voltar ao deck
/// quando os sinais persistirem.
///
/// A transição passa pela máquina de estados (<c>IServiceOrderService</c>), nunca por escrita direta
/// em <c>os.Status</c>: é dela que saem o histórico, o <c>ActivityLog</c> e
/// <c>service_order.cancelled</c>. Ator sem papel = sistema (DOMINIO §3 coluna S).
/// </summary>
public sealed class RadarAutoCancelJob : IScheduledJob
{
    /// <summary>Motivo gravado em <c>ServiceOrder.CancelReason</c> (RAD-06).</summary>
    public const string MotivoSemRetorno = "sem_retorno";

    /// <summary>Teto por execução, para o tick não virar um lote longo numa base antiga.</summary>
    public const int MaximoPorExecucao = 25;

    private readonly AppDbContext _db;
    private readonly IServiceOrderService _os;
    private readonly ILogger<RadarAutoCancelJob> _log;
    private readonly TimeProvider _relogio;

    public RadarAutoCancelJob(AppDbContext db, IServiceOrderService os, ILogger<RadarAutoCancelJob> log,
        TimeProvider? relogio = null)
    {
        _db = db;
        _os = os;
        _log = log;
        _relogio = relogio ?? TimeProvider.System;
    }

    public string Key => "radar.auto_cancel";

    /// <summary>De 6 em 6 horas: a conta é em dias, não em minutos.</summary>
    public TimeSpan Interval => TimeSpan.FromHours(6);

    public async Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct)
    {
        var settings = await _db.TenantSettings.AsNoTracking().FirstOrDefaultAsync(ct);
        if (settings is null || !settings.RadarEnabled) return;

        var dias = settings.RadarContactAutoCancelDays;
        if (dias <= 0) return;   // 0 desliga o cancelamento automático

        var limite = _relogio.GetUtcNow().UtcDateTime.AddDays(-dias);

        var paradas = await _db.ServiceOrders
            .Where(o => o.Origin == ServiceOrderOrigin.Radar
                        && o.Status == ServiceOrderStatus.Contact
                        && o.CustomerRepliedAt == null
                        && o.CreatedAt <= limite)
            .OrderBy(o => o.CreatedAt)
            .Take(MaximoPorExecucao)
            .ToListAsync(ct);

        if (paradas.Count == 0) return;

        var canceladas = 0;
        foreach (var os in paradas)
        {
            ct.ThrowIfCancellationRequested();

            var resultado = await _os.AplicarTransicaoAsync(new PedidoDeTransicao(
                tenantId, os.Id, ServiceOrderStatus.Cancelled,
                new DadosDaTransicao(
                    Papel: null,                       // sistema
                    AtorNome: "Sistema",
                    Motivo: MotivoSemRetorno,
                    Justificativa: $"Sem retorno do cliente em {dias} dias após a sugestão do Radar.")), ct);

            if (resultado.Ok) canceladas++;
            else _log.LogInformation("Radar: OS #{Numero} não pôde ser cancelada ({Code}).", os.Number, resultado.Erro?.Code);
        }

        if (canceladas > 0)
            _log.LogInformation("Radar: {Qtd} atendimento(s) cancelado(s) por falta de retorno no tenant {TenantId}.",
                canceladas, tenantId);
    }
}
