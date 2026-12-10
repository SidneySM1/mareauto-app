using MareAuto.Domain.Entities;

namespace MareAuto.Domain.Events;

/// <summary>
/// Eventos do módulo <c>orcamento</c> (NOTIFICACOES §3). As chaves são EXATAMENTE as do catálogo,
/// porque a seed de <c>mensagens</c> já tem uma <c>NotificationRule</c> e um <c>MessageTemplate</c>
/// com cada um desses nomes — errar uma letra significa evento sem regra (o despachante loga e não
/// manda nada).
///
/// Os templates semeados citam estas variáveis, então elas são o CONTRATO destes eventos:
/// <c>{{orcamento.total}}</c>, <c>{{orcamento.link}}</c>, <c>{{orcamento.validade}}</c>,
/// <c>{{orcamento.itensAprovados}}</c>, <c>{{orcamento.itensTotal}}</c>,
/// <c>{{orcamento.motivoRecusa}}</c>, <c>{{orcamento.itemExtra}}</c> e
/// <c>{{orcamento.itemExtraValor}}</c> — mais tudo o que vem do <see cref="OsContexto"/>
/// (cliente, veículo, OS). Valores vão CRUS (decimal, DateTime): quem formata em pt-BR é o
/// <c>TemplateRenderer</c>.
///
/// Toda publicação é <c>AppDbContext.AddEvent(...)</c> + <c>IUnitOfWork.CommitAsync</c> — mesma
/// transação da mutação (NOTIFICACOES §7).
/// </summary>
public static class QuoteEventKeys
{
    public const string Sent = "quote.sent";
    public const string Reminder = "quote.reminder";
    public const string Approved = "quote.approved";
    public const string PartiallyApproved = "quote.partially_approved";
    public const string Rejected = "quote.rejected";
    public const string Expired = "quote.expired";
    public const string AdditionalPending = "quote.additional_pending";
    public const string AdditionalAuthorization = "quote.additional_authorization";
    public const string UpdateRequested = "quote.update_requested";

    /// <summary>Tipo de entidade nos eventos e no <c>ActivityLog</c> do orçamento.</summary>
    public const string EntidadeQuote = nameof(Quote);

    /// <summary>Tipo de entidade do item (ActivityLog de edição de linha).</summary>
    public const string EntidadeQuoteItem = nameof(QuoteItem);

    public static readonly IReadOnlyList<string> Todos =
    [
        Sent, Reminder, Approved, PartiallyApproved, Rejected, Expired,
        AdditionalPending, AdditionalAuthorization, UpdateRequested,
    ];
}

/// <summary>
/// Fatos do orçamento que os templates citam. Montado uma vez por mutação e reaproveitado pelos
/// eventos dela, para <c>{{orcamento.total}}</c> sair igual em todas as mensagens da mesma decisão.
/// </summary>
/// <param name="QuoteId">Id do orçamento (entidade do evento).</param>
/// <param name="Versao">Versão vigente.</param>
/// <param name="Round">Round corrente (RN-14).</param>
/// <param name="Total">Total de todos os itens.</param>
/// <param name="TotalAprovado">Total dos itens aprovados — é o que a OS passa a cobrar.</param>
/// <param name="ItensTotal">Quantos itens o orçamento tem (fora as linhas de desconto).</param>
/// <param name="ItensAprovados">Quantos itens o cliente aprovou.</param>
/// <param name="ValidaAte">Validade (RN-18); nulo em rascunho.</param>
/// <param name="Link">URL de <c>/p/os/{token}/orcamento</c>.</param>
/// <param name="Estimativa">É estimativa sem o carro (RN-19).</param>
/// <param name="MotivoRecusa">Motivo da recusa total, já em português.</param>
/// <param name="ItemExtra">Descrição do item adicional (round) que a equipe/cliente precisa ver.</param>
/// <param name="ItemExtraValor">Valor do item adicional.</param>
public sealed record QuoteContexto(
    Guid QuoteId,
    int Versao,
    int Round,
    decimal Total,
    decimal TotalAprovado,
    int ItensTotal,
    int ItensAprovados,
    DateTime? ValidaAte = null,
    string? Link = null,
    bool Estimativa = false,
    string? MotivoRecusa = null,
    string? ItemExtra = null,
    decimal? ItemExtraValor = null,
    /// <summary>
    /// Lista dos itens a decidir, já formatada para a mensagem (ORC-11). Vem pronta de
    /// <c>ItensParaMensagem</c> porque o renderizador de template não monta lista — e porque o
    /// corte pelo limite de 1000 caracteres tem de respeitar a linha inteira do item.
    /// </summary>
    string? ItensTexto = null)
{
    /// <summary>Variáveis <c>orcamento.*</c> acrescentadas às do <see cref="OsContexto"/>.</summary>
    public void Aplicar(Dictionary<string, object?> v)
    {
        v["orcamento.versao"] = Versao;
        v["orcamento.round"] = Round;
        v["orcamento.total"] = Total;
        v["orcamento.totalAprovado"] = TotalAprovado;
        v["orcamento.itensTotal"] = ItensTotal;
        v["orcamento.itensAprovados"] = ItensAprovados;
        v["orcamento.validade"] = ValidaAte;
        v["orcamento.link"] = Link;
        v["orcamento.estimativa"] = Estimativa;
        v["orcamento.motivoRecusa"] = MotivoRecusa;
        v["orcamento.itemExtra"] = ItemExtra;
        v["orcamento.itemExtraValor"] = ItemExtraValor;
        v["orcamento.itens"] = ItensTexto;
    }
}

/// <summary>
/// Base dos eventos do orçamento: entidade é a <c>Quote</c> (o sino leva para a aba Orçamento da OS),
/// mas as variáveis trazem cliente, veículo e OS do <see cref="OsContexto"/>. O <c>ajuste</c> roda
/// DENTRO do construtor porque <c>Variables</c> é <c>init</c>.
/// </summary>
public abstract record QuoteEvent : DomainEvent
{
    protected QuoteEvent(string key, OsContexto os, QuoteContexto quote, bool avisaCliente,
        Action<Dictionary<string, object?>>? ajuste = null)
        : base(key, os.TenantId, QuoteEventKeys.EntidadeQuote, quote.QuoteId)
    {
        Os = os;
        Quote = quote;
        if (avisaCliente) CustomerId = os.CustomerId;

        var v = os.Variaveis();
        quote.Aplicar(v);
        // O deep link do sino aponta para a aba Orçamento, não para o resumo da OS.
        v[DomainEventKeys.Link] = $"/os/{os.ServiceOrderId}?aba=orcamento";
        ajuste?.Invoke(v);
        Variables = v;
    }

    public OsContexto Os { get; }
    public QuoteContexto Quote { get; }
}

/// <summary>
/// T11/T13/T16 — orçamento enviado ao cliente. NOTIFICACOES §3: sai sempre, nunca é coalescido
/// (dedupe de 60 min por versão), e a Recepção recebe o in-app.
/// </summary>
public sealed record QuoteSentEvent : QuoteEvent
{
    public QuoteSentEvent(OsContexto os, QuoteContexto quote, Guid? actorId)
        : base(QuoteEventKeys.Sent, os, quote, avisaCliente: true) =>
        ActorId = actorId;
}

/// <summary>
/// ORC-04 — lembrete depois de <c>QuoteReminderHours</c> sem resposta. 1× por orçamento
/// (<c>ReminderSentAt</c>); ator sistema (job).
/// </summary>
public sealed record QuoteReminderEvent : QuoteEvent
{
    public QuoteReminderEvent(OsContexto os, QuoteContexto quote)
        : base(QuoteEventKeys.Reminder, os, quote, avisaCliente: true)
    {
    }
}

/// <summary>
/// T15 total (ou T09, a estimativa confirmada) — aprovação. Confirma ao cliente e avisa mecânico,
/// Recepção e grupo da oficina.
/// </summary>
public sealed record QuoteApprovedEvent : QuoteEvent
{
    public QuoteApprovedEvent(OsContexto os, QuoteContexto quote, Guid? actorId, bool reativo = false)
        : base(QuoteEventKeys.Approved, os, quote, avisaCliente: true, ajuste: v =>
        {
            var extras = os.UsuariosExtras(mecanico: true, auxiliar: true, agente: true);
            if (extras.Length > 0) v[DomainEventKeys.DestinatariosUsuarios] = extras;
        })
    {
        ActorId = actorId;
        // Decisão pelo link público é resposta do próprio cliente: pode usar a janela reativa (RN-34).
        IsReactive = reativo;
    }
}

/// <summary>T15 parcial — só a equipe é avisada (o cliente já sabe o que escolheu).</summary>
public sealed record QuotePartiallyApprovedEvent : QuoteEvent
{
    public QuotePartiallyApprovedEvent(OsContexto os, QuoteContexto quote, Guid? actorId, bool reativo = false)
        : base(QuoteEventKeys.PartiallyApproved, os, quote, avisaCliente: false, ajuste: v =>
        {
            var extras = os.UsuariosExtras(mecanico: true, agente: true);
            if (extras.Length > 0) v[DomainEventKeys.DestinatariosUsuarios] = extras;
        })
    {
        ActorId = actorId;
        IsReactive = reativo;
    }
}

/// <summary>
/// Recusa total (T18, decisão pública sem nenhum item aprovado, ou aprovação manual com todos
/// recusados). Aviso de ATENÇÃO à equipe: liberar o veículo ou fazer contato?
/// </summary>
public sealed record QuoteRejectedEvent : QuoteEvent
{
    public QuoteRejectedEvent(OsContexto os, QuoteContexto quote, Guid? actorId, bool reativo = false)
        : base(QuoteEventKeys.Rejected, os, quote, avisaCliente: false, ajuste: v =>
        {
            var extras = os.UsuariosExtras(agente: true);
            if (extras.Length > 0) v[DomainEventKeys.DestinatariosUsuarios] = extras;
        })
    {
        ActorId = actorId;
        IsReactive = reativo;
    }
}

/// <summary>RN-18 — o job marcou <c>Expired</c>. In-app à Recepção e ao Comercial, com as ações.</summary>
public sealed record QuoteExpiredEvent : QuoteEvent
{
    public QuoteExpiredEvent(OsContexto os, QuoteContexto quote)
        : base(QuoteEventKeys.Expired, os, quote, avisaCliente: false)
    {
    }
}

/// <summary>
/// RN-14 — item novo entrou no <c>Round+1</c>. Avisa a EQUIPE para revisar antes de pedir
/// autorização ao cliente (o pedido ao cliente é o evento abaixo).
/// </summary>
public sealed record QuoteAdditionalPendingEvent : QuoteEvent
{
    public QuoteAdditionalPendingEvent(OsContexto os, QuoteContexto quote, Guid? actorId)
        : base(QuoteEventKeys.AdditionalPending, os, quote, avisaCliente: false, ajuste: v =>
        {
            var extras = os.UsuariosExtras(agente: true);
            if (extras.Length > 0) v[DomainEventKeys.DestinatariosUsuarios] = extras;
        }) =>
        ActorId = actorId;
}

/// <summary>RN-14 — pedido de autorização do serviço adicional ao cliente, pelo MESMO link.</summary>
public sealed record QuoteAdditionalAuthorizationEvent : QuoteEvent
{
    public QuoteAdditionalAuthorizationEvent(OsContexto os, QuoteContexto quote, Guid? actorId)
        : base(QuoteEventKeys.AdditionalAuthorization, os, quote, avisaCliente: true) =>
        ActorId = actorId;
}

/// <summary>
/// API §8.1 — o cliente pediu orçamento atualizado num link vencido. Ator é o próprio cliente
/// (sem <c>ActorId</c>) e o evento é REATIVO: a Recepção recebe na hora.
/// </summary>
public sealed record QuoteUpdateRequestedEvent : QuoteEvent
{
    public QuoteUpdateRequestedEvent(OsContexto os, QuoteContexto quote)
        : base(QuoteEventKeys.UpdateRequested, os, quote, avisaCliente: false) =>
        IsReactive = true;
}
