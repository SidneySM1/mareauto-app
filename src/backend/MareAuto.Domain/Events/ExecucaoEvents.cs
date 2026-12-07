namespace MareAuto.Domain.Events;

/// <summary>
/// Eventos do módulo <c>execucao</c> (NOTIFICACOES §3). <b>Não há record novo aqui de propósito</b>:
/// todos os seis eventos do módulo falam DA ORDEM DE SERVIÇO, e os records já existem em
/// <c>OsEvents.cs</c> — um record por chave, dono só um (é o que a própria documentação daquele
/// arquivo diz). Criar um <c>ExecucaoPartsRequestedEvent</c> ao lado do
/// <c>ServiceOrderPartsRequestedEvent</c> daria duas formas de publicar a MESMA chave, e a seed de
/// <c>mensagens</c> tem uma regra só por chave.
///
/// O que fica aqui é o contrato do módulo: QUAIS chaves ele publica, QUEM as publica e POR QUE —
/// para o integrador e o próximo módulo não precisarem procurar.
///
/// <list type="table">
///   <item><term><c>service_order.in_progress</c></term><description>T19, publicado pelo
///   <c>ServiceOrderService</c> quando o primeiro <c>WorkLog</c> <c>Work</c> começa (RN-22). O
///   módulo não publica à mão: pede a transição e a máquina de estados publica.</description></item>
///   <item><term><c>service_order.waiting_parts</c></term><description>T20/T22, idem — disparado pelo
///   pedido de peça <c>Blocking</c> (RN-23) com <c>DadosDaTransicao.PecaNome</c> preenchido, que é a
///   variável <c>{{peca.nome}}</c> do template.</description></item>
///   <item><term><c>service_order.parts_requested</c></term><description><b>Publicado pelo módulo</b>
///   (<c>PartRequestService</c>) a cada <c>PartRequest</c> criado — não é transição, então não tem
///   quem o publique por nós. Record: <c>ServiceOrderPartsRequestedEvent</c>.</description></item>
///   <item><term><c>service_order.parts_received</c></term><description>Pedido <c>Delivered</c>: vem
///   de T25 quando era o último bloqueante; quando não há transição (pedido normal, ou OS que não
///   estava parada) o módulo publica com <c>ServiceOrderPartsReceivedEvent</c>, senão o mecânico
///   nunca saberia que a peça chegou.</description></item>
///   <item><term><c>service_order.ready</c></term><description>T23, pelo <c>ReadyService</c> via
///   transição.</description></item>
///   <item><term><c>service_order.eta_changed</c></term><description><c>IServiceOrderService.AlterarPrazoAsync</c>
///   (EXE-07) — motivo obrigatório; o pátio usa a mesma porta que o detalhe da OS.</description></item>
/// </list>
/// </summary>
public static class ExecucaoEventKeys
{
    /// <summary>T19 — execução começou (publicado pela transição).</summary>
    public const string InProgress = OsEventKeys.InProgress;

    /// <summary>T20/T22 — OS parada esperando peça/terceiro (publicado pela transição).</summary>
    public const string WaitingParts = OsEventKeys.WaitingParts;

    /// <summary>Pedido de peça criado — publicado pelo <c>PartRequestService</c>.</summary>
    public const string PartsRequested = OsEventKeys.PartsRequested;

    /// <summary>Peça entregue ao mecânico — transição T25 ou publicação direta do módulo.</summary>
    public const string PartsReceived = OsEventKeys.PartsReceived;

    /// <summary>T23 — pronto para retirada.</summary>
    public const string Ready = OsEventKeys.Ready;

    /// <summary>Prazo prometido alterado (EXE-07).</summary>
    public const string EtaChanged = OsEventKeys.EtaChanged;

    /// <summary>Reatribuição em lote (EQP-04) também avisa o mecânico novo.</summary>
    public const string Assigned = OsEventKeys.Assigned;

    /// <summary>Todas as chaves que o módulo pode publicar, direta ou indiretamente.</summary>
    public static readonly string[] Todas =
    [
        InProgress, WaitingParts, PartsRequested, PartsReceived, Ready, EtaChanged, Assigned,
    ];

    /// <summary>Entidade dos eventos e do <c>ActivityLog</c> das ações do pátio que mexem na OS.</summary>
    public const string EntidadeOs = OsEventKeys.EntidadeOs;

    /// <summary><c>ActivityLog.entityType</c> do apontamento de tempo.</summary>
    public const string EntidadeWorkLog = "WorkLog";

    /// <summary><c>ActivityLog.entityType</c> do pedido de peça.</summary>
    public const string EntidadePartRequest = "PartRequest";

    /// <summary><c>ActivityLog.entityType</c> do resultado de checklist.</summary>
    public const string EntidadeChecklistResult = "ChecklistResult";

    /// <summary><c>ActivityLog.entityType</c> do modelo de checklist (editado pelas Configurações).</summary>
    public const string EntidadeChecklistTemplate = "ChecklistTemplate";
}
