using MareAuto.Domain.Entities;

namespace MareAuto.Domain.Events;

/// <summary>
/// Eventos do módulo `pesquisa` (NOTIFICACOES §3). As chaves são exatamente <c>survey.sent</c>,
/// <c>survey.answered</c> e <c>survey.low_score</c> — a seed de `mensagens` tem uma
/// <c>NotificationRule</c> com esse nome para cada uma, e os templates esperam as variáveis
/// <c>pesquisa.link</c>, <c>pesquisa.nota</c>, <c>pesquisa.comentario</c>, <c>veiculo.modelo</c> e
/// <c>os.numero</c> (NOTIFICACOES §4). <c>cliente.nome</c>/<c>cliente.primeiroNome</c> e
/// <c>oficina.nome</c> o dispatcher acrescenta sozinho a partir de <c>CustomerId</c>.
/// </summary>
public sealed record SurveySentEvent : DomainEvent
{
    public const string Key = "survey.sent";

    /// <summary>
    /// Convite da pesquisa ao cliente (WhatsApp, janela do cliente). Transacional por decisão 22 do
    /// PLANO: a pesquisa é parte do atendimento, não marketing — logo não conta no teto semanal.
    /// </summary>
    public SurveySentEvent(SatisfactionSurvey pesquisa, string link, int osNumero, string veiculo)
        : base(Key, pesquisa.TenantId, nameof(SatisfactionSurvey), pesquisa.Id)
    {
        CustomerId = pesquisa.CustomerId;
        Variables = new Dictionary<string, object?>
        {
            ["pesquisa.link"] = link,
            ["os.numero"] = osNumero,
            ["veiculo.modelo"] = veiculo,
            [DomainEventKeys.Link] = "/pesquisas",
        };
    }
}

/// <summary>
/// Cliente respondeu (in-app para Gerente/Dono e para o mecânico da OS). Reativo: é resposta a uma
/// ação do próprio cliente, então pode usar a janela estendida.
/// </summary>
public sealed record SurveyAnsweredEvent : DomainEvent
{
    public const string Key = "survey.answered";

    public SurveyAnsweredEvent(SatisfactionSurvey pesquisa, int osNumero, string veiculo)
        : base(Key, pesquisa.TenantId, nameof(SatisfactionSurvey), pesquisa.Id)
    {
        CustomerId = pesquisa.CustomerId;
        IsReactive = true;
        var vars = new Dictionary<string, object?>
        {
            ["pesquisa.nota"] = pesquisa.Score,
            ["pesquisa.comentario"] = Comentario(pesquisa.Comment),
            ["os.numero"] = osNumero,
            ["veiculo.modelo"] = veiculo,
            [DomainEventKeys.Link] = "/pesquisas",
        };

        // O mecânico da OS recebe junto com a gerência (NOTIFICACOES §3: "Gerente/Dono; mecânico").
        if (pesquisa.MechanicId is { } mecanico)
            vars[DomainEventKeys.DestinatariosUsuarios] = mecanico;

        Variables = vars;
    }

    /// <summary>Sem comentário o template não pode terminar em dois pontos no vazio.</summary>
    internal static string Comentario(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? "sem comentário" : texto.Trim();
}

/// <summary>
/// Nota ≤ 6 (crítico): Gerente e Dono no sino e no WhatsApp da equipe, para retornar no mesmo dia.
/// Vai junto com <see cref="SurveyAnsweredEvent"/> — são regras diferentes, com destinatários e
/// severidade diferentes, e cada uma tem o próprio dedupe por pesquisa.
/// </summary>
public sealed record SurveyLowScoreEvent : DomainEvent
{
    public const string Key = "survey.low_score";

    public SurveyLowScoreEvent(SatisfactionSurvey pesquisa, int osNumero, string veiculo)
        : base(Key, pesquisa.TenantId, nameof(SatisfactionSurvey), pesquisa.Id)
    {
        CustomerId = pesquisa.CustomerId;
        Variables = new Dictionary<string, object?>
        {
            ["pesquisa.nota"] = pesquisa.Score,
            ["pesquisa.comentario"] = SurveyAnsweredEvent.Comentario(pesquisa.Comment),
            ["os.numero"] = osNumero,
            ["veiculo.modelo"] = veiculo,
            [DomainEventKeys.Link] = "/pesquisas",
        };
    }
}
