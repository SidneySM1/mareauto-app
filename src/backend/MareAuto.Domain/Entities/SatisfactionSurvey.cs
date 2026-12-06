using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Pesquisa de satisfação de uma OS entregue (DOMINIO §2.18; SAT-01a). Uma por OS: o
/// <c>SurveySendJob</c> cria a linha <c>SurveyDelayHours</c> depois da entrega, dispara
/// <c>survey.sent</c> com o link público e o cliente responde em <c>/p/pesquisa/{token}</c>.
///
/// Os vínculos para fora do módulo são Guid solto, sem navegação nem FK: <see cref="ServiceOrderId"/>
/// é do módulo <c>os</c> e <see cref="CustomerId"/>/<see cref="MechanicId"/> de <c>clientes</c>/
/// <c>equipe</c> (PLANO §3). Ler dados da OS é tarefa de <c>IPesquisaOsPort</c>.
///
/// O link público usa <see cref="PublicTokenVersion"/> (FUN-11, escopo <c>survey</c>): nada de token
/// guardado e incrementar a versão revoga o link já enviado.
/// </summary>
public class SatisfactionSurvey : TenantEntity
{
    /// <summary>OS entregue que originou a pesquisa — única por tenant (DOMINIO §2.18, <c>UX</c>).</summary>
    public Guid ServiceOrderId { get; set; }

    public Guid CustomerId { get; set; }

    /// <summary>Mecânico responsável na entrega, para o NPS por mecânico (TELAS §3.23).</summary>
    public Guid? MechanicId { get; set; }

    public int PublicTokenVersion { get; set; } = 1;

    /// <summary>Quando a mensagem com o link foi disparada (<c>survey.sent</c>).</summary>
    public DateTime? SentAt { get; set; }

    public DateTime? AnsweredAt { get; set; }

    /// <summary>Nota de 0 a 10 (NPS). Nula enquanto o cliente não responde.</summary>
    public short? Score { get; set; }

    public string? Comment { get; set; }

    /// <summary>Sentimento do comentário (IA-04, P2). Até a IA entrar, derivado da nota.</summary>
    public string? Sentiment { get; set; }

    /// <summary>Temas do comentário (IA-04, P2).</summary>
    public string[]? Themes { get; set; }

    /// <summary>Nota ≤ 6 abre tarefa de retorno (SAT-01a); o retorno registrado fecha a tarefa.</summary>
    public bool FollowUpRequired { get; set; }

    public Guid? FollowUpDoneById { get; set; }

    public string? FollowUpNotes { get; set; }

    /// <summary>Quando o link de avaliação pública (Google) foi oferecido — nota ≥ 9.</summary>
    public DateTime? ReviewLinkShownAt { get; set; }

    // ───────────────────────── Derivados ─────────────────────────

    public bool Respondida => AnsweredAt is not null;

    /// <summary>Retorno já registrado (fecha o destaque da nota baixa).</summary>
    public bool RetornoFeito => FollowUpDoneById is not null || FollowUpNotes is not null;

    /// <summary>Faixa do NPS da nota (promotor ≥ 9, neutro 7–8, detrator ≤ 6).</summary>
    public NpsCategory? Categoria => Score is { } nota ? NpsCategorias.De(nota) : null;

    /// <summary>Nota baixa ainda sem retorno — é o que a tela destaca e o evento <c>survey.low_score</c> cobra.</summary>
    public bool RetornoPendente => FollowUpRequired && !RetornoFeito;
}
