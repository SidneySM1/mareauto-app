using MareAuto.Domain.Abstractions;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Niveis.Jobs;

/// <summary>
/// O recálculo diário do lado cliente dos níveis (NIVEIS §4: "<c>TiersWorker</c> diário, junto do
/// recálculo do plano preventivo, às 02:00, idempotente, com recálculo manual sob demanda").
/// Executado pelo <c>SchedulerWorker</c> da fundação — <b>não há worker próprio aqui</b> —, que já
/// entrega <paramref name="localNow"/> no fuso da oficina e o <c>AppDbContext</c> recortado.
///
/// <b>02:00 e não de hora em hora</b>: as métricas são de janela de 12 meses e o selo não muda
/// durante o dia por nada que a recepção faça. Recalcular a cada hora pagaria sete agregações sobre a
/// base inteira para mudar quase nada — e quem precisa do número agora tem
/// <c>POST /api/niveis/cliente/recalcular</c>.
///
/// <b>Idempotência em duas camadas</b>, porque o <c>SchedulerWorker</c> guarda a última execução em
/// memória e reiniciar o processo rodaria tudo de novo:
/// <list type="number">
///   <item>janela de 02:00–02:59 e uma vez por data por tenant (memória do processo);</item>
///   <item><b>o banco</b>: se o <c>CalculatedAt</c> mais recente da oficina já é de hoje (hora local),
///     não roda. É esta camada que vale de verdade — ela sobrevive a reinício e a dois processos.</item>
/// </list>
/// A terceira camada é o próprio recálculo, que compara antes e depois: rodar duas vezes no mesmo dia
/// não gera segunda linha de histórico nem segundo aviso de subida de nível.
/// </summary>
public sealed class NiveisClienteJob : IScheduledJob
{
    /// <summary>Hora local do recálculo (NIVEIS §4), junto do plano preventivo.</summary>
    public static readonly TimeOnly Horario = new(2, 0);

    /// <summary>Largura da janela de disparo: um atraso pontual do tick não faz o dia ser perdido.</summary>
    public static readonly TimeSpan Janela = TimeSpan.FromMinutes(59);

    private readonly INiveisClienteService _servico;
    private readonly IUnitOfWork _uow;
    private readonly ILogger<NiveisClienteJob> _logger;

    /// <summary>Última data já calculada por tenant (guarda do processo; a guarda real é o banco).</summary>
    private static readonly Dictionary<Guid, DateOnly> UltimaExecucao = [];
    private static readonly object Trava = new();

    public NiveisClienteJob(INiveisClienteService servico, IUnitOfWork uow, ILogger<NiveisClienteJob> logger)
    {
        _servico = servico;
        _uow = uow;
        _logger = logger;
    }

    public string Key => "niveis.cliente";

    /// <summary>De 15 em 15 min: a janela de uma hora nunca escapa e o custo fora dela é zero.</summary>
    public TimeSpan Interval => TimeSpan.FromMinutes(15);

    public async Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct)
    {
        var agora = TimeOnly.FromDateTime(localNow);
        if (agora < Horario || agora >= Horario.Add(Janela)) return;

        var flags = await _servico.FlagsAsync(tenantId, ct);
        if (!flags.Ligado) return;

        var hoje = DateOnly.FromDateTime(localNow);

        lock (Trava)
        {
            if (UltimaExecucao.TryGetValue(tenantId, out var ultima) && ultima == hoje) return;
        }

        // Guarda de banco: o fuso da oficina é o que conta ("hoje" às 02:00 em São Paulo não é o
        // mesmo dia em UTC), então a comparação usa a diferença entre agora e o último cálculo.
        var calculadoEm = await _servico.CalculadoEmAsync(tenantId, ct);
        if (calculadoEm is { } ultimoCalculo)
        {
            var localDoUltimo = ultimoCalculo + (localNow - DateTime.UtcNow);
            if (DateOnly.FromDateTime(localDoUltimo) == hoje)
            {
                lock (Trava) UltimaExecucao[tenantId] = hoje;
                return;
            }
        }

        var mudancas = await _servico.RecalcularAsync(tenantId, DateTime.UtcNow, ct);

        // O commit é aqui: é ele que despacha customer.tier_up / tier_down / vip_granted /
        // vip_removed na mesma transação da mudança (NOTIFICACOES §7).
        await _uow.CommitAsync(ct);

        lock (Trava) UltimaExecucao[tenantId] = hoje;

        if (mudancas > 0)
            _logger.LogInformation("Níveis do cliente recalculados no tenant {TenantId}: {Qtd} mudança(s).",
                tenantId, mudancas);
    }
}
