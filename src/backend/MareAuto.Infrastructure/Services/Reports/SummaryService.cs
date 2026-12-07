using System.Globalization;
using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Domain.ServiceOrders;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Reports;

/// <summary>
/// Monta e envia os dois resumos agendados (REL-03, P2; NOTIFICACOES §6).
///
/// As CHAVES das variáveis não são escolha deste arquivo: são exatamente as que
/// <c>MessagingSeedDefaults</c> escreveu nos templates semeados ("📊 {{oficina.nome}} —
/// {{resumo.data}}\nRecebido: {{resumo.recebido}}…"). Variável que falta sai como vazio no meio da
/// frase, e um resumo com buraco é pior que resumo nenhum — por isso TODAS são preenchidas, mesmo
/// quando a resposta é "—".
///
/// Três regras de comportamento que vêm da operação, não do código:
/// <list type="number">
///   <item><b>Dinheiro desligado não vira zero.</b> Sem <c>FinanceEnabled</c>, "Recebido" sai como
///   "—": dizer "R$ 0,00" ao dono num dia de movimento seria mentir com precisão.</item>
///   <item><b>Uma vez por dia, garantido pelo banco.</b> <c>ScheduledReportRun</c> com
///   <c>UX(TenantId, ReportKey, RunDate)</c>; o <c>SchedulerWorker</c> guarda a última execução em
///   memória e reiniciar a API às 19:05 mandaria tudo de novo.</item>
///   <item><b>"Enviar agora" reenvia.</b> Quem clica no botão está pedindo de propósito, então o
///   evento vai com <c>IgnorarDedupe</c> e a linha do dia é ATUALIZADA (não duplicada).</item>
/// </list>
/// </summary>
public sealed class SummaryService : ISummaryService
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Dias no pátio que fazem o carro contar como "parado" no resumo (NOTIFICACOES §6).</summary>
    public const int DiasDePatioParado = 3;

    /// <summary>Quantos mecânicos e serviços entram nas listas do resumo semanal.</summary>
    public const int ItensNasListas = 5;

    /// <summary>Texto do dia sem nada a relatar (NOTIFICACOES §6).</summary>
    public const string SemMovimento = "Sem movimento hoje";

    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IReportsService _relatorios;
    private readonly RadarParaRelatorios _radar;
    private readonly ILogger<SummaryService> _log;
    private readonly TimeProvider _relogio;

    public SummaryService(AppDbContext db, IUnitOfWork uow, IReportsService relatorios,
        RadarParaRelatorios radar, ILogger<SummaryService> log, TimeProvider? relogio = null)
    {
        _db = db;
        _uow = uow;
        _relatorios = relatorios;
        _radar = radar;
        _log = log;
        _relogio = relogio ?? TimeProvider.System;
    }

    // ───────────────────────── Resumo do dia ─────────────────────────

    public async Task<ResultadoDeResumo> EnviarDiarioAsync(Guid tenantId, DateOnly dia, bool manual, CancellationToken ct)
    {
        var contexto = await ContextoAsync(tenantId, ct);
        if (!contexto.Settings.DailySummaryEnabled && !manual)
            return ResultadoDeResumo.Nao("O resumo diário está desligado nas Configurações.", dia);

        var periodo = new PeriodoDeRelatorio(dia, dia, AgrupamentoDeRelatorio.Dia, contexto.Fuso);
        var variaveis = await VariaveisDoDiaAsync(tenantId, periodo, contexto, ct);

        return await PublicarAsync(tenantId, ChavesDeRelatorio.ResumoDiario, dia, manual, variaveis,
            vars => new DailySummaryEvent(tenantId, vars), ct);
    }

    private async Task<Dictionary<string, object?>> VariaveisDoDiaAsync(
        Guid tenantId, PeriodoDeRelatorio dia, ContextoDoTenant contexto, CancellationToken ct)
    {
        var faturamento = await _relatorios.FaturamentoAsync(tenantId, dia, ct);
        var os = await _relatorios.OsAsync(tenantId, dia, ct);

        var abertas = await _db.ServiceOrders.AsNoTracking()
            .CountAsync(o => o.TenantId == tenantId
                             && o.Status != ServiceOrderStatus.Delivered
                             && o.Status != ServiceOrderStatus.Cancelled, ct);

        // Lista local (e não a estática da máquina de estados) porque é `List<T>.Contains` que o EF
        // traduz para `IN (...)` sem surpresa em nenhum provedor.
        var statusNoPatio = ServiceOrderStateMachine.NoPatio.ToList();
        var noPatio = await _db.ServiceOrders.AsNoTracking()
            .CountAsync(o => o.TenantId == tenantId && statusNoPatio.Contains(o.Status), ct);

        var corteDoParado = dia.FimUtc.AddDays(-DiasDePatioParado);
        var patioParado = await _db.ServiceOrders.AsNoTracking()
            .CountAsync(o => o.TenantId == tenantId && statusNoPatio.Contains(o.Status)
                             && o.LastStatusChangeAt < corteDoParado, ct);

        var amanha = dia.Ate.AddDays(1);
        var agendaAmanha = await _db.Appointments.AsNoTracking()
            .CountAsync(a => a.TenantId == tenantId && a.Date == amanha
                             && a.Status != AppointmentStatus.Cancelled
                             && a.Status != AppointmentStatus.NoShow, ct);

        var avaliacoes = await _db.SatisfactionSurveys.AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.AnsweredAt != null
                        && s.AnsweredAt >= dia.InicioUtc && s.AnsweredAt < dia.FimUtc && s.Score != null)
            .Select(s => s.Score!.Value)
            .ToListAsync(ct);

        var teaser = await _radar.TeaserAsync(tenantId, dia.InicioUtc, dia.FimUtc, ct);

        decimal? recebido = null;
        decimal? aReceber = null;
        if (contexto.Settings.FinanceEnabled)
        {
            var financeiro = await _relatorios.FinanceiroAsync(tenantId, dia, ct);
            recebido = financeiro.Recebido;
            aReceber = financeiro.AReceber;
        }

        var houveMovimento = faturamento.Totais.OsEntregues > 0 || os.Criadas > 0
                             || os.Aprovacao.Enviados > 0 || (recebido ?? 0m) > 0m;

        var vars = new Dictionary<string, object?>
        {
            ["resumo.data"] = dia.Ate.ToString("dd/MM/yyyy", PtBr),
            ["resumo.recebido"] = Dinheiro(recebido),
            ["resumo.aReceber"] = Dinheiro(aReceber),
            ["resumo.abertas"] = abertas,
            ["resumo.entregues"] = faturamento.Totais.OsEntregues,
            ["resumo.orcEnviados"] = os.Aprovacao.Enviados,
            ["resumo.orcAprovados"] = os.Aprovacao.Aprovados + os.Aprovacao.ParcialmenteAprovados,
            ["resumo.taxa"] = Percentual(os.Aprovacao.TaxaPorOrcamento),
            ["resumo.patio"] = noPatio,
            ["resumo.patioParado"] = patioParado,
            ["resumo.agendaAmanha"] = agendaAmanha,
            ["resumo.matches"] = teaser.Disponivel ? teaser.MatchesHoje : "—",
            ["resumo.avaliacoes"] = avaliacoes.Count == 0
                ? "nenhuma"
                : $"{avaliacoes.Count} (média {avaliacoes.Select(n => (double)n).Average().ToString("0.0", PtBr)})",
            ["resumo.faturamento"] = Dinheiro(faturamento.Totais.Total),
            ["resumo.criadas"] = os.Criadas,
        };

        // Dia sem nada: o título do sino diz isso de frente, em vez de uma linha de zeros que o
        // dono aprende a ignorar (NOTIFICACOES §6).
        if (!houveMovimento)
        {
            vars["resumo.semMovimento"] = SemMovimento;
            vars[DomainEventKeys.TituloPronto] = $"Resumo do dia — {SemMovimento.ToLowerInvariant()}";
        }

        return vars;
    }

    // ───────────────────────── Resumo da semana ─────────────────────────

    public async Task<ResultadoDeResumo> EnviarSemanalAsync(Guid tenantId, DateOnly dia, bool manual, CancellationToken ct)
    {
        var contexto = await ContextoAsync(tenantId, ct);
        if (!contexto.Settings.WeeklySummaryEnabled && !manual)
            return ResultadoDeResumo.Nao("O resumo semanal está desligado nas Configurações.", dia);

        // A semana FECHADA: de segunda a domingo anteriores ao dia do envio (segunda, 08:00).
        var segundaDestaSemana = dia.AddDays(-((int)dia.DayOfWeek + 6) % 7);
        var inicio = segundaDestaSemana.AddDays(-7);
        var fim = segundaDestaSemana.AddDays(-1);
        var periodo = new PeriodoDeRelatorio(inicio, fim, AgrupamentoDeRelatorio.Dia, contexto.Fuso);

        var variaveis = await VariaveisDaSemanaAsync(tenantId, periodo, ct);

        return await PublicarAsync(tenantId, ChavesDeRelatorio.ResumoSemanal, dia, manual, variaveis,
            vars => new WeeklySummaryEvent(tenantId, vars), ct);
    }

    private async Task<Dictionary<string, object?>> VariaveisDaSemanaAsync(
        Guid tenantId, PeriodoDeRelatorio semana, CancellationToken ct)
    {
        var atual = await _relatorios.FaturamentoAsync(tenantId, semana, ct);
        var anterior = await _relatorios.FaturamentoAsync(tenantId, semana.Anterior(), ct);
        var mecanicos = await _relatorios.MecanicosAsync(tenantId, semana, ct);
        var catalogo = await _relatorios.CatalogoAsync(tenantId, semana, ct);
        var clientes = await _relatorios.ClientesAsync(tenantId, semana, ct);
        var funil = await _relatorios.FunilDoRadarAsync(tenantId, semana, ct);

        var porMecanico = mecanicos
            .Where(m => m.OsConcluidas > 0)
            .Take(ItensNasListas)
            .Select(m => $"{PrimeiroNome(m.Nome)} {m.OsConcluidas}")
            .ToList();

        var topServicos = catalogo.TopServicos
            .Take(ItensNasListas)
            .Select(s => $"{s.Descricao} ({s.Vezes})")
            .ToList();

        return new Dictionary<string, object?>
        {
            ["resumo.periodo"] = $"{semana.De:dd/MM} a {semana.Ate:dd/MM}",
            // Faturamento é o TOTAL DAS OS ENTREGUES, não o recebido: existe com ou sem o módulo
            // financeiro (é o orçamento aprovado que virou serviço feito).
            ["resumo.faturamento"] = Dinheiro(atual.Totais.Total),
            ["resumo.variacao"] = Variacao(atual.Totais.Total, anterior.Totais.Total),
            ["resumo.ticket"] = Dinheiro(atual.TicketMedio),
            ["resumo.porMecanico"] = porMecanico.Count == 0 ? "—" : string.Join(" · ", porMecanico),
            ["resumo.topServicos"] = topServicos.Count == 0 ? "—" : string.Join(" · ", topServicos),
            ["resumo.recusados"] = catalogo.MaisRecusados.Sum(i => i.Vezes),
            ["resumo.inativos"] = clientes.SemRetorno6Meses,
            ["resumo.radarConversao"] = funil.Disponivel ? Percentual(funil.TaxaDeConversao) : "—",
            ["resumo.entregues"] = atual.Totais.OsEntregues,
        };
    }

    // ───────────────────────── Publicação e idempotência ─────────────────────────

    private async Task<ResultadoDeResumo> PublicarAsync(
        Guid tenantId, string chave, DateOnly dia, bool manual,
        Dictionary<string, object?> variaveis, Func<Dictionary<string, object?>, IDomainEvent> montar,
        CancellationToken ct)
    {
        var jaEnviado = await _db.ScheduledReportRuns
            .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.ReportKey == chave && r.RunDate == dia, ct);

        if (jaEnviado is not null && !manual)
            return new ResultadoDeResumo(false, "Este resumo já foi enviado hoje.", dia, variaveis);

        var destino = await DestinoAsync(tenantId, chave, ct);
        var json = JsonSerializer.Serialize(VariaveisPublicaveis(variaveis));
        var agora = _relogio.GetUtcNow().UtcDateTime;

        if (jaEnviado is null)
        {
            _db.ScheduledReportRuns.Add(new ScheduledReportRun
            {
                TenantId = tenantId,
                ReportKey = chave,
                RunDate = dia,
                SentAt = agora,
                Destination = destino,
                SummaryJson = json,
            });
        }
        else
        {
            jaEnviado.SentAt = agora;
            jaEnviado.Destination = destino;
            jaEnviado.SummaryJson = json;
            // Reenvio pedido na mão: sem isto o despachante suprimiria por dedupe de 24 h e o botão
            // "Enviar agora" não faria nada visível.
            variaveis[DomainEventKeys.IgnorarDedupe] = true;
        }

        _db.AddEvent(montar(variaveis));

        try
        {
            await _uow.CommitAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            // Corrida entre dois processos: o índice único fez o trabalho dele. Não é erro de
            // operação — o resumo saiu uma vez, que é o combinado.
            _log.LogInformation(ex, "Resumo {Chave} de {Dia} já havia sido gravado por outro processo.", chave, dia);
            return new ResultadoDeResumo(false, "Este resumo já foi enviado hoje.", dia, variaveis);
        }

        return new ResultadoDeResumo(true, manual && jaEnviado is not null ? "Resumo reenviado." : "Resumo enviado.",
            dia, variaveis);
    }

    /// <summary>
    /// Para onde o resumo vai, em texto curto para a tela (sem telefone — isso é dado pessoal e a
    /// fila do outbox já guarda).
    /// </summary>
    private async Task<string> DestinoAsync(Guid tenantId, string chave, CancellationToken ct)
    {
        var eventKey = chave == ChavesDeRelatorio.ResumoSemanal
            ? RelatoriosEventKeys.Weekly
            : RelatoriosEventKeys.DailyOwner;

        var regra = await _db.NotificationRules.AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.EventKey == eventKey)
            .Select(r => new { r.Roles, r.GroupJid })
            .FirstOrDefaultAsync(ct);

        if (regra is null) return "Dono e Gerente";

        var papeis = regra.Roles.Select(PapelEmPortugues).ToList();
        var texto = papeis.Count == 0 ? "ninguém configurado" : string.Join(", ", papeis);
        return string.IsNullOrWhiteSpace(regra.GroupJid) ? texto : $"{texto} + grupo da oficina";
    }

    /// <summary>
    /// Só as variáveis de conteúdo vão para o <c>SummaryJson</c>: as reservadas (prefixo <c>_</c>)
    /// são instrução para o despachante, não informação do resumo.
    /// </summary>
    private static Dictionary<string, object?> VariaveisPublicaveis(Dictionary<string, object?> variaveis) =>
        variaveis.Where(v => !v.Key.StartsWith(DomainEventKeys.Prefixo))
            .ToDictionary(v => v.Key, v => v.Value);

    public async Task<IReadOnlyList<ResumoEnviado>> HistoricoAsync(Guid tenantId, int limite, CancellationToken ct)
    {
        var linhas = await _db.ScheduledReportRuns.AsNoTracking()
            .Where(r => r.TenantId == tenantId)
            .OrderByDescending(r => r.SentAt)
            .Take(Math.Clamp(limite, 1, 200))
            .Select(r => new { r.Id, r.ReportKey, r.RunDate, r.SentAt, r.Destination, r.SummaryJson })
            .ToListAsync(ct);

        return linhas
            .Select(r => new ResumoEnviado(r.Id, r.ReportKey, ChavesDeRelatorio.Rotulo(r.ReportKey),
                r.RunDate, r.SentAt, r.Destination, r.SummaryJson))
            .ToList();
    }

    // ───────────────────────── Apoio ─────────────────────────

    private sealed record ContextoDoTenant(TenantSettings Settings, TimeZoneInfo Fuso);

    private async Task<ContextoDoTenant> ContextoAsync(Guid tenantId, CancellationToken ct)
    {
        var fusoId = await _db.Tenants.AsNoTracking()
            .Where(t => t.Id == tenantId).Select(t => t.Timezone).FirstOrDefaultAsync(ct);

        var settings = await _db.TenantSettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct) ?? new TenantSettings { TenantId = tenantId };

        return new ContextoDoTenant(settings, FusoHorario.Obter(fusoId));
    }

    /// <summary>"R$ 1.234,56"; <c>null</c> (módulo financeiro desligado) sai como "—", nunca como zero.</summary>
    public static string Dinheiro(decimal? valor) =>
        valor is null ? "—" : valor.Value.ToString("C2", PtBr);

    public static string Percentual(decimal valor) => valor.ToString("0.#", PtBr) + "%";

    /// <summary>"+12%", "−8%" ou "igual"; sem base de comparação, "sem base".</summary>
    public static string Variacao(decimal atual, decimal anterior)
    {
        if (anterior == 0m) return atual == 0m ? "igual" : "sem base";
        var delta = (atual - anterior) / anterior * 100m;
        var arredondado = Math.Round(delta, 0, MidpointRounding.AwayFromZero);
        if (arredondado == 0m) return "igual";
        return (arredondado > 0 ? "+" : "−") + Math.Abs(arredondado).ToString("0", PtBr) + "%";
    }

    private static string PrimeiroNome(string? nome)
    {
        var limpo = nome?.Trim();
        if (string.IsNullOrEmpty(limpo)) return "Equipe";
        var espaco = limpo.IndexOf(' ');
        return espaco > 0 ? limpo[..espaco] : limpo;
    }

    private static string PapelEmPortugues(string papel) => papel switch
    {
        nameof(UserRole.Owner) => "Dono",
        nameof(UserRole.Manager) => "Gerente",
        nameof(UserRole.Receptionist) => "Recepção",
        nameof(UserRole.Sales) => "Comercial",
        nameof(UserRole.Mechanic) => "Mecânico",
        nameof(UserRole.MechanicAssistant) => "Auxiliar",
        nameof(UserRole.Finance) => "Financeiro",
        nameof(UserRole.Stock) => "Estoquista",
        _ => papel,
    };
}
