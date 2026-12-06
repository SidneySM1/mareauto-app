using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Prova jurídica unificada (DOMINIO §2.6): UM modelo de registro serve ao termo de check-in, à
/// aprovação do orçamento e ao termo de entrega — muda só o <see cref="Kind"/>. Assim a oficina
/// guarda sempre o mesmo conjunto (quem aceitou, como, quando, de qual IP, qual texto e qual hash),
/// seja por assinatura na tela, pelo link no celular do cliente, por print de conversa, por terceiro
/// que retirou o carro ou por recusa de assinar com testemunha.
///
/// <see cref="DocumentHash"/> é o SHA-256 do conteúdo aceito (itens + termo): se alguém editar o
/// texto depois, o hash não fecha e a adulteração aparece.
/// </summary>
public class AcceptanceRecord : TenantEntity
{
    public Guid ServiceOrderId { get; set; }

    /// <summary>Orçamento aceito (só em <see cref="AcceptanceKind.QuoteApproval"/>).</summary>
    public Guid? QuoteId { get; set; }

    public AcceptanceKind Kind { get; set; } = AcceptanceKind.CheckIn;
    public AcceptanceMethod Method { get; set; } = AcceptanceMethod.ScreenSignature;

    public string SignerName { get; set; } = string.Empty;

    /// <summary>CPF/CNPJ de quem assinou, só dígitos (terceiro que retira o carro).</summary>
    public string? SignerDocument { get; set; }

    /// <summary>Vínculo do terceiro com o cliente ("filho", "motorista da empresa").</summary>
    public string? Relationship { get; set; }

    /// <summary>Testemunha da recusa de assinatura (o usuário logado) — obrigatória em <c>Refused</c>.</summary>
    public Guid? WitnessUserId { get; set; }

    public DecisionChannel? DecisionChannel { get; set; }

    public string? Ip { get; set; }
    public string? UserAgent { get; set; }

    /// <summary>SHA-256 (hex minúsculo) do conteúdo aceito.</summary>
    public string DocumentHash { get; set; } = string.Empty;

    /// <summary>Texto exato que a pessoa leu e aceitou.</summary>
    public string? TermTextSnapshot { get; set; }

    /// <summary>PNG da assinatura (<see cref="Attachment"/> com <c>Kind=Signature</c>).</summary>
    public Guid? SignatureAttachmentId { get; set; }

    /// <summary>Print/áudio que comprova o aceite (<c>Kind=ApprovalEvidence</c>).</summary>
    public Guid? EvidenceAttachmentId { get; set; }

    /// <summary>Consentimento de marketing colhido no termo de check-in (RN-08); nulo nos outros tipos.</summary>
    public bool? MarketingConsentGranted { get; set; }

    public DateTime AcceptedAt { get; set; } = DateTime.UtcNow;

    public ServiceOrder? ServiceOrder { get; set; }

    /// <summary>
    /// SHA-256 hex do conteúdo aceito. Fica aqui (e não num serviço) para endpoint, worker e teste
    /// calcularem o hash do MESMO jeito — duas implementações do mesmo hash tornariam a prova inútil.
    /// </summary>
    public static string Hash(params string?[] partes)
    {
        var conteudo = string.Join("\n", partes.Select(p => p ?? string.Empty));
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(conteudo));
        return Convert.ToHexStringLower(bytes);
    }
}
