using MareAuto.Domain.Entities;

namespace MareAuto.Domain.Events;

/// <summary>
/// Os dois eventos que o módulo <c>relatorios</c> publica (NOTIFICACOES §3 grupo "Resumos" e §6;
/// REL-03, P2). Nenhum outro: <c>service_order.stale</c> é do módulo <c>os</c> e
/// <c>team.daily_agenda</c> é da <c>agenda</c>, mesmo aparecendo na mesma tabela de resumos.
///
/// As chaves são as MESMAS strings de <c>MessagingSeedDefaults</c> — errar uma letra significa
/// evento sem regra, e o despachante loga um aviso e não manda nada (silêncio, não erro). Por isso
/// as constantes.
/// </summary>
public static class RelatoriosEventKeys
{
    /// <summary><c>DailySummaryHour</c> (19h local): o dia da oficina em oito números.</summary>
    public const string DailyOwner = "summary.daily_owner";

    /// <summary>Segunda, 08:00 local: a semana contra a anterior.</summary>
    public const string Weekly = "summary.weekly";

    /// <summary>Tipo de entidade dos resumos no <c>ActivityLog</c> e no evento.</summary>
    public const string EntidadeResumo = nameof(ScheduledReportRun);

    /// <summary>Deep link do sino (TELAS §3.24).</summary>
    public const string LinkDaTela = "/relatorios";
}

/// <summary>
/// <c>summary.daily_owner</c>: WhatsApp da equipe + grupo + sino, para Dono e Gerente, uma vez por
/// dia (dedupe de 24 h na regra e <c>ScheduledReportRun</c> no job).
///
/// As chaves de <see cref="DomainEvent.Variables"/> são EXATAMENTE as do template semeado em
/// <c>MessagingSeedDefaults</c> ("📊 {{oficina.nome}} — {{resumo.data}}…"). Variável que falta sai
/// como texto vazio na mensagem, e um resumo com buraco no meio é pior que resumo nenhum: por isso
/// o construtor pede todas, inclusive as que podem ser "—".
/// </summary>
public sealed record DailySummaryEvent : DomainEvent
{
    public const string Key = RelatoriosEventKeys.DailyOwner;

    /// <param name="tenantId">Oficina.</param>
    /// <param name="variaveis">
    /// Mapa <c>resumo.*</c> montado pelo <c>SummaryService</c> (data, recebido, aReceber, abertas,
    /// entregues, orcEnviados, orcAprovados, taxa, patio, patioParado, agendaAmanha, matches,
    /// avaliacoes). Já vem formatado em pt-BR: quem formata é quem sabe se o módulo financeiro está
    /// ligado — o template não tem como escrever "—".
    /// </param>
    public DailySummaryEvent(Guid tenantId, IReadOnlyDictionary<string, object?> variaveis)
        : base(Key, tenantId, nameof(Tenant), tenantId)
    {
        var vars = new Dictionary<string, object?>(variaveis)
        {
            [DomainEventKeys.Link] = RelatoriosEventKeys.LinkDaTela,
        };
        Variables = vars;
    }
}

/// <summary>
/// <c>summary.weekly</c>: segunda às 08:00, para Dono, Gerente e Comercial (o Comercial entra porque
/// a conversão do Radar é dele). Dedupe de uma semana na regra; <c>ScheduledReportRun</c> no job.
/// </summary>
public sealed record WeeklySummaryEvent : DomainEvent
{
    public const string Key = RelatoriosEventKeys.Weekly;

    /// <param name="tenantId">Oficina.</param>
    /// <param name="variaveis">
    /// Mapa <c>resumo.*</c> do template semeado (periodo, faturamento, variacao, ticket,
    /// porMecanico, topServicos, recusados, inativos, radarConversao).
    /// </param>
    public WeeklySummaryEvent(Guid tenantId, IReadOnlyDictionary<string, object?> variaveis)
        : base(Key, tenantId, nameof(Tenant), tenantId)
    {
        var vars = new Dictionary<string, object?>(variaveis)
        {
            [DomainEventKeys.Link] = RelatoriosEventKeys.LinkDaTela,
        };
        Variables = vars;
    }
}
