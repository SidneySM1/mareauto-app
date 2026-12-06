using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Registro de consentimento por finalidade (DOMINIO §2.3; CLI-03; RN-08). A tabela é append-only:
/// conceder e revogar são linhas novas, e vale o registro MAIS RECENTE por (canal, finalidade) — é
/// isso que dá a trilha de evidência que a LGPD pede.
///
/// <see cref="ConsentPurpose.Transactional"/> nasce concedido ao cadastrar o cliente com WhatsApp
/// (execução do contrato: não bloqueia o check-in). <see cref="ConsentPurpose.Marketing"/> só existe
/// como <c>Granted=true</c> quando alguém registrou o opt-in.
/// </summary>
public class CustomerConsent : TenantEntity
{
    public Guid CustomerId { get; set; }
    public Customer? Customer { get; set; }

    public ConsentChannel Channel { get; set; } = ConsentChannel.WhatsApp;
    public ConsentPurpose Purpose { get; set; } = ConsentPurpose.Transactional;

    /// <summary>true = concedeu; false = revogou (opt-out).</summary>
    public bool Granted { get; set; }

    public ConsentSource Source { get; set; } = ConsentSource.Registration;

    /// <summary>Evidência em texto ("cadastro na recepção", "autorizou por telefone em 06/12").</summary>
    public string? EvidenceText { get; set; }

    /// <summary>Aceite assinado que serviu de evidência (check-in). FK solta: <c>AcceptanceRecord</c> é do módulo `os`.</summary>
    public Guid? AcceptanceRecordId { get; set; }

    /// <summary>Quem registrou (nulo quando foi o próprio cliente pelo link público ou pelo WhatsApp).</summary>
    public Guid? CapturedByUserId { get; set; }

    /// <summary>IP de quem registrou — exigido na origem <see cref="ConsentSource.PublicLink"/>.</summary>
    public string? Ip { get; set; }
}
