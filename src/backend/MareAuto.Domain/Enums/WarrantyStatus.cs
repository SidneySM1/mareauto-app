namespace MareAuto.Domain.Enums;

/// <summary>
/// Situação de uma <c>ServiceWarranty</c> (DOMINIO §7; §2.11). Gravada como string.
///
/// A ordem importa para quem lê a tela: <c>Active</c> é a única que o cliente pode acionar,
/// <c>Expired</c> é consequência do tempo (job), <c>Claimed</c> é consequência de um retorno e
/// <c>Void</c> é decisão humana (exige <c>VoidReason</c> — API §12).
/// </summary>
public enum WarrantyStatus
{
    /// <summary>Vigente: dentro do prazo e do km.</summary>
    Active,

    /// <summary>Venceu por data (<c>EndsAt</c>) ou por km (<c>EndKm</c>) — o que vier primeiro (RN-27).</summary>
    Expired,

    /// <summary>Acionada: existe uma OS de retorno em garantia ligada a ela (RN-28).</summary>
    Claimed,

    /// <summary>Anulada pela oficina (uso indevido, peça do cliente…) com motivo obrigatório.</summary>
    Void,
}
