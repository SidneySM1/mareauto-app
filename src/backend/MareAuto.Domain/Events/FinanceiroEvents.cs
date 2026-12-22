using MareAuto.Domain.Entities;

namespace MareAuto.Domain.Events;

/// <summary>
/// Eventos do módulo <c>financeiro</c> (NOTIFICACOES §3). As chaves são EXATAMENTE
/// <c>payment.received</c>, <c>payment.pending</c> e <c>receivable.overdue</c>: a seed de
/// <c>mensagens</c> (<c>MessagingSeedDefaults</c>) já tem uma <c>NotificationRule</c> e os
/// <c>MessageTemplate</c>s com esses nomes, e errar uma letra significa evento sem regra — o
/// despachante loga e não manda nada.
///
/// Variáveis que os templates semeados citam (NOTIFICACOES §4):
/// <list type="bullet">
///   <item><c>payment.received</c> → <c>pagamento.valor</c>, <c>pagamento.forma</c>, <c>os.numero</c>,
///   <c>os.link</c>;</item>
///   <item><c>payment.pending</c> → <c>pagamento.valor</c>, <c>os.numero</c>,
///   <c>parcela.vencimento</c>, <c>pagamento.pix</c>, <c>usuario.nome</c>, <c>cliente.nome</c>;</item>
///   <item><c>receivable.overdue</c> → <c>parcela.valor</c>, <c>parcela.vencimento</c>,
///   <c>os.numero</c>, <c>pagamento.pix</c>, <c>cliente.nome</c>.</item>
/// </list>
/// <c>cliente.nome</c>/<c>cliente.primeiroNome</c>, <c>oficina.nome</c> e <c>link.optout</c> o
/// despachante acrescenta sozinho a partir de <c>CustomerId</c> — só o que ele NÃO sabe vem aqui.
///
/// <c>payment.received</c> é uma das três exceções da coalescência por OS (RN-35): o recibo sai
/// sempre, mesmo que outro aviso tenha saído há 5 minutos.
/// </summary>
public static class FinanceiroEventKeys
{
    /// <summary>Pagamento registrado (recibo ao cliente + sino do Financeiro).</summary>
    public const string PaymentReceived = "payment.received";

    /// <summary>
    /// Entrega com "Pagar depois" autorizado (FIN-02). A máquina de estados já declara este evento em
    /// T26 (<c>ServiceOrderStateMachine</c>), mas quem o PUBLICA é este módulo: é aqui que as
    /// parcelas existem e que se sabe o vencimento a dizer ao cliente.
    /// </summary>
    public const string PaymentPending = "payment.pending";

    /// <summary>Parcela vencida: 3 e 10 dias após o vencimento, máximo 2 avisos (FIN-03).</summary>
    public const string ReceivableOverdue = "receivable.overdue";

    public const string EntidadePagamento = nameof(Payment);
    public const string EntidadeParcela = nameof(Receivable);

    /// <summary>Deep link do sino: a tela do financeiro.</summary>
    public const string LinkDaTela = "/financeiro";

    /// <summary>Deep link da aba A receber.</summary>
    public const string LinkDasParcelas = "/financeiro/receber";
}

/// <summary>
/// Pagamento registrado (WC + IA). Vai no balcão, no sinal e na quitação de parcela — em todos os
/// casos o cliente recebe a confirmação com o valor e a forma, e o link público serve de recibo.
/// </summary>
public sealed record PaymentReceivedEvent : DomainEvent
{
    public const string Key = FinanceiroEventKeys.PaymentReceived;

    /// <param name="pagamento">Linha recém-gravada (<c>Status=Paid</c>).</param>
    /// <param name="osNumero">Número da OS, como o cliente lê ("OS 1234").</param>
    /// <param name="forma">Forma já em pt-BR ("PIX", "Cartão de crédito") — vem de <c>Rotulos</c>.</param>
    /// <param name="linkDaOs">Link público de acompanhamento, que faz o papel de recibo.</param>
    public PaymentReceivedEvent(Payment pagamento, int osNumero, string forma, string? linkDaOs)
        : base(Key, pagamento.TenantId, FinanceiroEventKeys.EntidadePagamento, pagamento.Id)
    {
        CustomerId = pagamento.CustomerId;
        ActorId = pagamento.ReceivedById;
        Variables = new Dictionary<string, object?>
        {
            // decimal: o TemplateRenderer formata como R$ 1.289,90 sozinho.
            ["pagamento.valor"] = pagamento.Amount,
            ["pagamento.forma"] = forma,
            ["os.numero"] = osNumero,
            ["os.link"] = linkDaOs ?? string.Empty,
            [DomainEventKeys.Link] = $"/os/{pagamento.ServiceOrderId}",
        };
    }
}

/// <summary>
/// Entrega com "Pagar depois" (WC + IA). Uma mensagem por ACORDO, não por parcela: o cliente recebe
/// o combinado inteiro com o primeiro vencimento, e a cobrança parcela a parcela é do
/// <c>receivable.overdue</c>.
/// </summary>
public sealed record PaymentPendingEvent : DomainEvent
{
    public const string Key = FinanceiroEventKeys.PaymentPending;

    /// <param name="primeiraParcela">Parcela de menor vencimento do acordo (dá a entidade e a data).</param>
    /// <param name="totalCombinado">Soma das parcelas — é o número que o cliente espera ver.</param>
    /// <param name="osNumero">Número da OS.</param>
    /// <param name="pixCopiaECola">Copia-e-cola do PIX do saldo; vazio quando a oficina não tem PIX.</param>
    /// <param name="autorizadoPor">Nome de quem autorizou (vai no sino da equipe).</param>
    /// <param name="nomeDoCliente">Nome do cliente para o texto do sino.</param>
    /// <param name="linkDaOs">
    /// Link público de acompanhamento — o do BOTÃO do template. Chegou em 15/12/2026: o template
    /// ganhou botão de URL em 14/12 e este evento só publicava o deep link interno do sino, então
    /// <c>ParametrosDaMeta.TokenDoBotao</c> voltava nulo, a Meta recusava e a mensagem caía na
    /// uazapi marcada como "Enviada".
    /// </param>
    public PaymentPendingEvent(Receivable primeiraParcela, decimal totalCombinado, int osNumero,
        string? pixCopiaECola, string? autorizadoPor, string? nomeDoCliente, string? linkDaOs = null)
        : base(Key, primeiraParcela.TenantId, FinanceiroEventKeys.EntidadeParcela, primeiraParcela.Id)
    {
        CustomerId = primeiraParcela.CustomerId;
        ActorId = primeiraParcela.AuthorizedById;
        var vars = new Dictionary<string, object?>
        {
            ["pagamento.valor"] = totalCombinado,
            ["os.numero"] = osNumero,
            // DateOnly: o renderer formata como 20/12/2026.
            ["parcela.vencimento"] = primeiraParcela.DueDate,
            ["pagamento.pix"] = pixCopiaECola ?? string.Empty,
            ["usuario.nome"] = autorizadoPor ?? "a oficina",
            ["cliente.nome"] = nomeDoCliente ?? string.Empty,
            [DomainEventKeys.Link] = FinanceiroEventKeys.LinkDasParcelas,
        };
        // Só entra quando existe: chave presente e vazia esconderia a falta de quem a procura.
        if (!string.IsNullOrWhiteSpace(linkDaOs)) vars["os.link"] = linkDaOs;
        Variables = vars;
    }
}

/// <summary>
/// Parcela vencida (IA + WC, aviso). Publicado pelo <c>ReceivableOverdueJob</c> em D+3 e D+10
/// (dedupe de 3 dias na regra semeada é a segunda guarda; a primeira é
/// <c>Receivable.RemindersSent</c>) e também pela cobrança manual de
/// <c>POST /api/financeiro/receber/{id}/cobrar</c>, que ignora o dedupe de propósito: alguém pediu.
/// </summary>
public sealed record ReceivableOverdueEvent : DomainEvent
{
    public const string Key = FinanceiroEventKeys.ReceivableOverdue;

    /// <param name="parcela">Parcela em aberto e vencida.</param>
    /// <param name="osNumero">Número da OS.</param>
    /// <param name="pixCopiaECola">Copia-e-cola do PIX do saldo da parcela; vazio sem PIX configurado.</param>
    /// <param name="nomeDoCliente">Nome do cliente para o texto do sino.</param>
    /// <param name="manual">Cobrança pedida na mão: ignora dedupe e coalescência.</param>
    /// <param name="linkDaOs">
    /// Link público de acompanhamento — o do BOTÃO do template. Chegou em 15/12/2026: o template
    /// ganhou botão de URL em 14/12 e este evento só publicava o deep link interno do sino, então
    /// <c>ParametrosDaMeta.TokenDoBotao</c> voltava nulo, a Meta recusava e a mensagem caía na
    /// uazapi marcada como "Enviada".
    /// </param>
    public ReceivableOverdueEvent(Receivable parcela, int osNumero, string? pixCopiaECola,
        string? nomeDoCliente, bool manual = false, string? linkDaOs = null)
        : base(Key, parcela.TenantId, FinanceiroEventKeys.EntidadeParcela, parcela.Id)
    {
        CustomerId = parcela.CustomerId;
        var vars = new Dictionary<string, object?>
        {
            ["parcela.valor"] = parcela.Saldo > 0m ? parcela.Saldo : parcela.Amount,
            ["parcela.vencimento"] = parcela.DueDate,
            ["os.numero"] = osNumero,
            ["pagamento.pix"] = pixCopiaECola ?? string.Empty,
            ["cliente.nome"] = nomeDoCliente ?? string.Empty,
            [DomainEventKeys.Link] = FinanceiroEventKeys.LinkDasParcelas,
        };

        if (manual) vars[DomainEventKeys.IgnorarDedupe] = true;
        // Só entra quando existe: chave presente e vazia esconderia a falta de quem a procura.
        if (!string.IsNullOrWhiteSpace(linkDaOs)) vars["os.link"] = linkDaOs;

        Variables = vars;
    }
}
