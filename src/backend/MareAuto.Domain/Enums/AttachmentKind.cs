namespace MareAuto.Domain.Enums;

/// <summary>Natureza do anexo (DOMINIO §7). Define ícone, prévia e visibilidade padrão.</summary>
public enum AttachmentKind
{
    Photo,
    Video,
    Document,
    /// <summary>PNG da assinatura de um <c>AcceptanceRecord</c>.</summary>
    Signature,
    /// <summary>Print/áudio que prova a aprovação do orçamento.</summary>
    ApprovalEvidence,
    /// <summary>Nota fiscal da entrega.</summary>
    Invoice,
    Other,
}
