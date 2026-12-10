using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Orçamento de uma OS (DOMINIO §2.7; ORC-01). Uma OS tem N versões; a VIGENTE é a de maior
/// <see cref="Version"/> que não está <see cref="QuoteStatus.Superseded"/> — é exatamente assim que a
/// ponte do módulo <c>os</c> (<c>OsBridge.QuoteVigenteAsync</c>) a procura, então nenhuma consulta
/// daqui pode usar outro critério.
///
/// Tem <c>xmin</c> como token de concorrência (DOMINIO §1): duas pessoas montando o mesmo orçamento
/// no balcão é o caso comum, e o <c>rowVersion</c> que o cliente leu é exigido nas ações de edição
/// (API §0) — divergência vira 409 <c>conflito_edicao</c>.
///
/// Vínculos para fora do módulo são Guid solto, sem navegação (<see cref="ServiceOrderId"/>,
/// <see cref="SentById"/>, <see cref="AcceptanceRecordId"/>): é o que deixa o módulo compilar
/// isolado (PLANO §3); as FKs entram na migration única do integrador.
///
/// Dois eixos convivem aqui e é importante não confundi-los:
/// <list type="bullet">
///   <item><b>Versão</b> (<see cref="Version"/>) — recomeça o orçamento do zero; a anterior vira
///   <c>Superseded</c> (RN-15). Só antes de qualquer aprovação, ou depois de recusa/expiração;</item>
///   <item><b>Round</b> (<see cref="CurrentRound"/>) — serviço adicional descoberto na execução
///   entra na MESMA versão com <c>Round+1</c> e não regride o status da OS (RN-14).</item>
/// </list>
/// </summary>
public class Quote : TenantEntity
{
    public Guid ServiceOrderId { get; set; }

    /// <summary>1, 2, 3… único por OS (<c>UX(TenantId, ServiceOrderId, Version)</c>).</summary>
    public int Version { get; set; } = 1;

    public QuoteStatus Status { get; set; } = QuoteStatus.Draft;

    /// <summary>
    /// Estimativa feita SEM o carro na oficina (RN-19; ORC-05). Só em OS <c>Contact</c>/<c>Scheduled</c>;
    /// o link mostra "estimativa sujeita a avaliação" e a pré-aprovação não muda o status da OS.
    /// T09 converte em orçamento formal.
    /// </summary>
    public bool IsEstimate { get; set; }

    /// <summary>Round corrente (RN-14). Itens novos durante a execução entram em <c>CurrentRound + 1</c>.</summary>
    public int CurrentRound { get; set; } = 1;

    public DateTime? SentAt { get; set; }

    /// <summary>Quem enviou ao cliente (<c>app_users.id</c>).</summary>
    public Guid? SentById { get; set; }

    /// <summary>
    /// SHA-256 do conteúdo que FOI ENVIADO (ORC-12), carimbado no envio por
    /// <c>ConteudoDoOrcamento.Hash</c>.
    ///
    /// Existe para a aprovação por RESPOSTA no WhatsApp ser defensável: "APROVO" só vale se o
    /// conteúdo de agora ainda for o que o cliente leu. Se alguém acrescentou um item depois do
    /// envio, a palavra não aprova nada e a recepção é avisada. Pelo link esse risco não existe —
    /// lá o cliente vê a tela no momento de decidir.
    /// </summary>
    public string? SentContentHash { get; set; }

    /// <summary><c>SentAt + QuoteValidityDays</c> (RN-18).</summary>
    public DateTime? ValidUntil { get; set; }

    public DateTime? DecidedAt { get; set; }

    /// <summary>Por onde a decisão chegou: link público, balcão, WhatsApp, telefone, pessoalmente.</summary>
    public DecisionChannel? DecisionChannel { get; set; }

    /// <summary>Prova da decisão (<c>AcceptanceRecord</c> com <c>Kind=QuoteApproval</c>, do módulo <c>os</c>).</summary>
    public Guid? AcceptanceRecordId { get; set; }

    // ── Totais de TODOS os itens da versão (RN-12) ──
    public decimal LaborTotal { get; set; }
    public decimal PartsTotal { get; set; }
    public decimal FeesTotal { get; set; }
    public decimal ThirdPartyTotal { get; set; }

    /// <summary>Soma dos descontos (sempre positiva; já abatida do <see cref="Total"/>).</summary>
    public decimal DiscountTotal { get; set; }

    public decimal Total { get; set; }

    /// <summary>Total apenas dos itens <see cref="ApprovalStatus.Approved"/> — é o que vai para a OS.</summary>
    public decimal ApprovedTotal { get; set; }

    /// <summary>Observação interna do orçamento (não vai para o cliente).</summary>
    public string? Notes { get; set; }

    /// <summary>Quando o lembrete de "sem resposta" saiu (1× por orçamento — ORC-04).</summary>
    public DateTime? ReminderSentAt { get; set; }

    public QuoteRejectionReason? RejectionReason { get; set; }

    /// <summary>Texto livre do motivo da recusa (opcional).</summary>
    public string? RejectionNote { get; set; }

    public ICollection<QuoteItem> Items { get; set; } = new List<QuoteItem>();

    /// <summary>Aceita decisão do cliente: enviado ou já decidido em parte (o round usa o mesmo link).</summary>
    public bool AceitaDecisao =>
        Status is QuoteStatus.Sent or QuoteStatus.PartiallyApproved or QuoteStatus.Approved;

    /// <summary>Ainda pode ser editado pela equipe (rascunho, enviado ou com round pendente).</summary>
    public bool Editavel =>
        Status is not (QuoteStatus.Superseded or QuoteStatus.Rejected);

    /// <summary>Venceu: estava <c>Sent</c> e passou de <see cref="ValidUntil"/> (RN-18).</summary>
    public bool Venceu(DateTime agoraUtc) =>
        Status == QuoteStatus.Sent && ValidUntil is { } limite && agoraUtc > limite;
}
