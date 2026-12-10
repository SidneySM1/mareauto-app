namespace MareAuto.Domain.Enums;

/// <summary>Como a prova foi colhida (DOMINIO §7; OS-11).</summary>
public enum AcceptanceMethod
{
    /// <summary>Assinatura no dedo, na tela da oficina.</summary>
    ScreenSignature,
    /// <summary>Assinada pelo cliente no celular dele, em <c>/p/os/{token}</c>.</summary>
    PublicLink,
    /// <summary>Print de conversa, áudio transcrito, e-mail (anexo em <c>EvidenceAttachmentId</c>).</summary>
    ManualEvidence,
    /// <summary>Retirada por terceiro (nome, documento e vínculo).</summary>
    ThirdParty,
    /// <summary>Cliente recusou assinar: exige testemunha (usuário logado).</summary>
    Refused,

    /// <summary>
    /// Cliente respondeu APROVO no WhatsApp (ORC-12). A prova é a mensagem recebida — guardada
    /// crua em <c>InboundMessage</c> com número, texto e horário — somada ao hash do conteúdo que
    /// tinha sido enviado, que é o que amarra a palavra ao que ele leu.
    /// </summary>
    WhatsAppReply,
}
