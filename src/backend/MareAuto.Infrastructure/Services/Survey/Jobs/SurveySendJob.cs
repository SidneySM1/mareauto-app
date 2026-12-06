using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Survey.Jobs;

/// <summary>
/// Dispara a pesquisa de satisfação <c>SurveyDelayHours</c> depois da entrega (SAT-01a; NOTIFICACOES
/// §3 <c>survey.sent</c>). Executado pelo <c>SchedulerWorker</c> da fundação, por tenant, com o
/// <c>CurrentTenant</c> já recortado.
///
/// O que o job respeita:
/// <list type="bullet">
/// <item>a flag <c>TenantSettings.SurveyEnabled</c> — desligada, não cria nem envia nada;</item>
/// <item>o consentimento transacional do cliente — a pesquisa é transacional (decisão 22 do PLANO),
/// então quem desligou os avisos do próprio serviço também não recebe o convite;</item>
/// <item>uma pesquisa por OS — garantido pelo índice único <c>(tenant_id, service_order_id)</c> e
/// pela consulta das OS já pesquisadas na janela (idempotência obrigatória: o worker roda a cada
/// arranque).</item>
/// </list>
///
/// A janela olha para trás além do atraso configurado (<see cref="JanelaDeRecuperacao"/>) para que
/// uma parada do processo não deixe OS entregues sem pesquisa; o que já tem pesquisa é descartado.
/// </summary>
public sealed class SurveySendJob : IScheduledJob
{
    /// <summary>Quanto tempo para trás o job recupera entregas que ficaram sem pesquisa.</summary>
    public static readonly TimeSpan JanelaDeRecuperacao = TimeSpan.FromDays(7);

    private readonly AppDbContext _db;
    private readonly ISurveyService _pesquisas;
    private readonly IPesquisaOsPort _os;
    private readonly IUnitOfWork _uow;
    private readonly ILogger<SurveySendJob> _log;
    private readonly TimeProvider _relogio;

    public SurveySendJob(AppDbContext db, ISurveyService pesquisas, IPesquisaOsPort os, IUnitOfWork uow,
        ILogger<SurveySendJob> log, TimeProvider? relogio = null)
    {
        _db = db;
        _pesquisas = pesquisas;
        _os = os;
        _uow = uow;
        _log = log;
        _relogio = relogio ?? TimeProvider.System;
    }

    public string Key => "survey.send";

    /// <summary>15 min basta: o atraso é medido em horas e a janela de envio é do dispatcher.</summary>
    public TimeSpan Interval => TimeSpan.FromMinutes(15);

    public async Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct)
    {
        var settings = await _db.TenantSettings.AsNoTracking()
            .Where(s => s.TenantId == tenantId)
            .Select(s => new { s.SurveyEnabled, s.SurveyDelayHours })
            .FirstOrDefaultAsync(ct);

        if (settings is null || !settings.SurveyEnabled) return;

        var agora = _relogio.GetUtcNow().UtcDateTime;
        var atraso = TimeSpan.FromHours(Math.Max(settings.SurveyDelayHours, 0));
        var ate = agora - atraso;
        var de = ate - JanelaDeRecuperacao;

        var entregues = await _os.EntreguesAsync(tenantId, de, ate, ct);
        if (entregues.Count == 0) return;

        // Uma consulta para todas as OS da janela: nada de N+1 nem de depender só do índice único.
        var ids = entregues.Select(e => e.OsId).ToList();
        var jaTemPesquisa = await _db.SatisfactionSurveys.IgnoreQueryFilters()
            .Where(s => s.TenantId == tenantId && ids.Contains(s.ServiceOrderId))
            .Select(s => s.ServiceOrderId)
            .ToListAsync(ct);

        var pendentes = entregues.Where(e => !jaTemPesquisa.Contains(e.OsId)).ToList();
        if (pendentes.Count == 0) return;

        var criadas = 0;
        var semConsentimento = 0;

        foreach (var os in pendentes)
        {
            ct.ThrowIfCancellationRequested();

            // Sem WhatsApp ou sem consentimento transacional o convite não tem como chegar; criar a
            // linha só estragaria a taxa de resposta com uma pesquisa que ninguém pode responder.
            if (!os.TransacionalPermitido || !os.TemWhatsApp || string.IsNullOrWhiteSpace(os.Telefone))
            {
                semConsentimento++;
                continue;
            }

            await _pesquisas.CriarParaOsAsync(tenantId, os, agora, ct);
            criadas++;
        }

        if (criadas == 0)
        {
            if (semConsentimento > 0)
                _log.LogDebug("Pesquisa: {Qtd} OS entregues sem consentimento/WhatsApp no tenant {TenantId}.", semConsentimento, tenantId);
            return;
        }

        // Um commit para o lote: as pesquisas e os eventos survey.sent saem na mesma transação.
        await _uow.CommitAsync(ct);
        _log.LogInformation("Pesquisa: {Qtd} convite(s) criado(s) no tenant {TenantId} ({Fora} sem consentimento).",
            criadas, tenantId, semConsentimento);
    }
}
