namespace MareAuto.Domain.Enums;

/// <summary>
/// Os 11 status da OS (CONTEXTO §6). Gravado como string. A máquina de estados
/// (transições T01–T29) é do módulo <c>os</c>, em <c>MareAuto.Domain.ServiceOrders.ServiceOrderStateMachine</c>;
/// aqui só o enum, que a fundação precisa para rótulos e para os contratos compartilhados.
/// </summary>
public enum ServiceOrderStatus
{
    /// <summary>Contato — vindo do Radar ou contato manual.</summary>
    Contact,
    /// <summary>Agendado.</summary>
    Scheduled,
    /// <summary>Recebido (deu entrada).</summary>
    CheckedIn,
    /// <summary>Em diagnóstico.</summary>
    Diagnosing,
    /// <summary>Orçamento enviado.</summary>
    QuoteSent,
    /// <summary>Aprovado (total ou parcial).</summary>
    Approved,
    /// <summary>Em execução.</summary>
    InProgress,
    /// <summary>Aguardando peças.</summary>
    WaitingParts,
    /// <summary>Pronto para retirada.</summary>
    Ready,
    /// <summary>Entregue.</summary>
    Delivered,
    /// <summary>Cancelado.</summary>
    Cancelled,
}
