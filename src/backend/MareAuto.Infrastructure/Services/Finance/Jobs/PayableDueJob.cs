using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Reminders;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Finance.Jobs;

/// <summary>
/// Contas a pagar (FIN-05): vira o que passou do vencimento, gera as ocorrências das contas fixas,
/// encerra as regras que acabaram e manda o briefing da manhã.
///
/// <para>
/// <b>Por que ESTADO roda sempre e MENSAGEM só na janela.</b> Marcar vencida e gerar ocorrência é
/// estado: tem de estar certo a qualquer hora que alguém abra a tela, então roda a cada tick. O
/// aviso é mensagem, e "as contas de hoje" é briefing das 9h — gotejar isso o dia inteiro faria o
/// dono desligar a categoria na primeira semana.
/// </para>
///
/// <para>
/// Diferente do <see cref="ReceivableOverdueJob"/>, que não olha a hora: lá quem agenda é a janela
/// de envio do CLIENTE (RN-34). Aqui o destinatário é a equipe e o grupo, e a janela da equipe é o
/// expediente inteiro — sem a guarda de hora, o resumo sairia à meia-noite.
/// </para>
/// </summary>
public sealed class PayableDueJob : IScheduledJob
{
    /// <summary>Teto de avisos por execução.</summary>
    public const int TetoDeAvisos = 50;

    /// <summary>Teto de ocorrências geradas por execução, somando todas as regras.</summary>
    public const int TetoDeOcorrencias = 100;

    /// <summary>Chave do dedupe do resumo diário, em <c>ScheduledReportRun</c>.</summary>
    public const string ChaveDoResumo = "payables_today";

    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IPayableService _contas;
    private readonly IPayableScheduleService _fixas;
    private readonly ILogger<PayableDueJob> _log;

    public PayableDueJob(AppDbContext db, IUnitOfWork uow, IPayableService contas,
        IPayableScheduleService fixas, ILogger<PayableDueJob> log)
    {
        _db = db;
        _uow = uow;
        _contas = contas;
        _fixas = fixas;
        _log = log;
    }

    public string Key => "finance.payable_due";

    public TimeSpan Interval => TimeSpan.FromHours(1);

    public async Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct)
    {
        var settings = await _db.TenantSettings.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
        if (settings is not { FinanceEnabled: true }) return;

        // Dia LOCAL da oficina: o vencimento é DateOnly e não pode virar à meia-noite UTC.
        var hoje = DateOnly.FromDateTime(localNow);

        // ── Estado: a qualquer hora ──
        var viradas = await _contas.MarcarVencidasAsync(tenantId, hoje, ct);
        var geradas = (await _fixas.GerarOcorrenciasAsync(tenantId, hoje, TetoDeOcorrencias, ct)).Count;
        var encerradas = await _fixas.EncerrarRegrasVencidasAsync(tenantId, hoje, ct);

        // ── Mensagem: só no lote da manhã ──
        var avisadas = 0;
        var resumo = false;
        if (HorariosDeLembrete.NaJanelaDoLote(localNow, HorariosDeLembrete.HorarioDoLote))
        {
            foreach (var conta in (await _contas.ParaAvisarAsync(tenantId, hoje, ct)).Take(TetoDeAvisos))
            {
                await _contas.PrepararAvisoAsync(conta, ct);
                avisadas++;
            }

            resumo = await PrepararResumoAsync(tenantId, hoje, ct);
        }

        if (viradas == 0 && geradas == 0 && encerradas == 0 && avisadas == 0 && !resumo) return;

        await _uow.CommitAsync(ct);
        _log.LogInformation(
            "Contas a pagar: {Viradas} vencida(s), {Geradas} gerada(s), {Encerradas} regra(s) encerrada(s), "
            + "{Avisadas} aviso(s){Resumo} no tenant {TenantId}.",
            viradas, geradas, encerradas, avisadas, resumo ? " e o resumo do dia" : string.Empty, tenantId);
    }

    /// <summary>
    /// O briefing da manhã, UMA VEZ POR DIA.
    ///
    /// <para>
    /// A guarda é a linha em <c>ScheduledReportRun</c> com índice único
    /// <c>(tenant, chave, dia)</c> — no BANCO, e não em memória. Reiniciar a API às 09:05 roda o
    /// job na hora, e sem isso o grupo receberia o mesmo resumo duas vezes.
    /// </para>
    /// </summary>
    private async Task<bool> PrepararResumoAsync(Guid tenantId, DateOnly hoje, CancellationToken ct)
    {
        var jaSaiu = await _db.ScheduledReportRuns.IgnoreQueryFilters()
            .AnyAsync(r => r.TenantId == tenantId && r.ReportKey == ChaveDoResumo && r.RunDate == hoje, ct);
        if (jaSaiu) return false;

        var abertas = await _db.Payables.IgnoreQueryFilters()
            .Where(c => c.TenantId == tenantId
                && (c.Status == PayableStatus.Pending || c.Status == PayableStatus.Overdue))
            .Select(c => new { c.DueDate, Saldo = c.Amount - c.PaidAmount })
            .ToListAsync(ct);

        var deHoje = abertas.Where(c => c.DueDate == hoje).ToList();
        var vencidas = abertas.Where(c => c.DueDate < hoje).ToList();

        // Dia sem conta nenhuma não vira mensagem: "nada vence hoje" todo dia é o ruído que faz
        // alguém silenciar o grupo, e aí o aviso que importa some junto.
        if (deHoje.Count == 0 && vencidas.Count == 0) return false;

        _db.AddEvent(new PayableDueTodayEvent(tenantId,
            deHoje.Count, deHoje.Sum(c => c.Saldo),
            vencidas.Count, vencidas.Sum(c => c.Saldo)));

        _db.ScheduledReportRuns.Add(new ScheduledReportRun
        {
            TenantId = tenantId,
            ReportKey = ChaveDoResumo,
            RunDate = hoje,
            SentAt = DateTime.UtcNow,
            Destination = "Grupo da oficina + sino do Financeiro",
        });

        return true;
    }

    /// <summary>
    /// Contas em aberto e vencidas de uma oficina — o recorte do painel, exposto aqui para o teste
    /// e o endpoint usarem a mesma consulta.
    /// </summary>
    public static IQueryable<Payable> Vencidas(AppDbContext db, Guid tenantId, DateOnly hoje) =>
        db.Payables.AsNoTracking()
            .Where(c => c.TenantId == tenantId
                && (c.Status == PayableStatus.Overdue
                    || (c.Status == PayableStatus.Pending && c.DueDate < hoje))
                && c.Amount > c.PaidAmount)
            .OrderBy(c => c.DueDate);
}
