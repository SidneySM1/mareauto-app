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

    // ── Contas a pagar (FIN-05) ─────────────────────────────────────────────────────────────
    //
    // REGRA INEGOCIAVEL: nenhum destes tem `CustomerId`. O despachante usa o CustomerId para
    // escolher o caminho do cliente — preencher aqui mandaria WhatsApp ao cliente sobre o aluguel
    // da oficina. Ha um teste cravando isso.

    /// <summary>Resumo das contas que vencem hoje: sino e grupo, uma vez por dia.</summary>
    public const string PayableDueToday = "payable.due_today";

    /// <summary>Conta vencida e em aberto. Sino e equipe — NAO vai ao grupo.</summary>
    public const string PayableOverdue = "payable.overdue";

    /// <summary>O sistema criou uma divida em nome da oficina; quem manda nela precisa saber.</summary>
    public const string PayableAuto = "payable.created_automatically";

    public const string EntidadeConta = nameof(Payable);

    /// <summary>Deep link da aba A pagar.</summary>
    public const string LinkDasContas = "/financeiro/a-pagar";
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

// ════════════════════════════════════════════════════════════════════════════════════════════
//  CONTAS A PAGAR (FIN-05)
//
//  Nenhum dos três define `CustomerId`, e isso é a regra do grupo inteiro — não um descuido de
//  cada um. O cliente não tem nada a ver com o aluguel, o salário e o contador da oficina, e o
//  despachante decide o caminho do cliente justamente por esse campo estar preenchido.
// ════════════════════════════════════════════════════════════════════════════════════════════

/// <summary>
/// O briefing da manhã: quantas contas vencem hoje e quanto somam. Vai ao sino e ao GRUPO da
/// oficina, uma vez por dia — é a pergunta das 9h ("o que eu pago hoje?") respondida antes de
/// alguém abrir o sistema.
/// </summary>
public sealed record PayableDueTodayEvent : DomainEvent
{
    public const string Key = FinanceiroEventKeys.PayableDueToday;

    /// <param name="tenantId">A oficina.</param>
    /// <param name="qtdHoje">Contas que vencem hoje.</param>
    /// <param name="totalHoje">Soma do saldo das de hoje.</param>
    /// <param name="qtdVencidas">Contas já vencidas e ainda em aberto.</param>
    /// <param name="totalVencido">Soma do saldo das vencidas.</param>
    public PayableDueTodayEvent(Guid tenantId, int qtdHoje, decimal totalHoje, int qtdVencidas, decimal totalVencido)
        : base(Key, tenantId, FinanceiroEventKeys.EntidadeConta, Guid.Empty)
    {
        Variables = new Dictionary<string, object?>
        {
            ["contas.qtdHoje"] = qtdHoje,
            ["contas.totalHoje"] = totalHoje,
            ["contas.qtdVencidas"] = qtdVencidas,
            ["contas.totalVencido"] = totalVencido,
            [DomainEventKeys.Link] = FinanceiroEventKeys.LinkDasContas,
        };
    }
}

/// <summary>
/// Uma conta venceu e segue em aberto. Sino e equipe; NÃO vai ao grupo — conta atrasada é
/// constrangimento, e o grupo da oficina tem gente que não precisa ver isso.
/// </summary>
public sealed record PayableOverdueEvent : DomainEvent
{
    public const string Key = FinanceiroEventKeys.PayableOverdue;

    /// <param name="conta">Conta vencida e em aberto.</param>
    /// <param name="favorecido">Para quem se paga, já resolvido (fornecedor ou texto livre).</param>
    /// <param name="categoria">Nome da categoria, como a oficina a chama hoje.</param>
    public PayableOverdueEvent(Payable conta, string favorecido, string categoria)
        : base(Key, conta.TenantId, FinanceiroEventKeys.EntidadeConta, conta.Id)
    {
        Variables = new Dictionary<string, object?>
        {
            ["conta.numero"] = conta.Number,
            ["conta.favorecido"] = favorecido,
            ["conta.valor"] = conta.Saldo > 0m ? conta.Saldo : conta.Amount,
            ["conta.vencimento"] = conta.DueDate,
            ["conta.categoria"] = categoria,
            [DomainEventKeys.Link] = FinanceiroEventKeys.LinkDasContas,
        };
    }
}

/// <summary>
/// O sistema lançou uma conta sozinho (pedido de compra recebido, comissão aprovada). Só o sino:
/// quem manda na oficina precisa saber que nasceu uma dívida em nome dela, mas isso não é notícia
/// de WhatsApp — e sino a cada boleto é o ruído que faz o dono desligar a categoria inteira.
/// </summary>
public sealed record PayableCreatedAutomaticallyEvent : DomainEvent
{
    public const string Key = FinanceiroEventKeys.PayableAuto;

    /// <param name="conta">A conta recém-criada.</param>
    /// <param name="favorecido">Para quem se paga.</param>
    /// <param name="origem">De onde veio, em português ("Pedido de compra #7").</param>
    public PayableCreatedAutomaticallyEvent(Payable conta, string favorecido, string origem)
        : base(Key, conta.TenantId, FinanceiroEventKeys.EntidadeConta, conta.Id)
    {
        Variables = new Dictionary<string, object?>
        {
            ["conta.numero"] = conta.Number,
            ["conta.favorecido"] = favorecido,
            ["conta.valor"] = conta.Amount,
            ["conta.vencimento"] = conta.DueDate,
            ["conta.origem"] = origem,
            [DomainEventKeys.Link] = FinanceiroEventKeys.LinkDasContas,
        };
    }
}
