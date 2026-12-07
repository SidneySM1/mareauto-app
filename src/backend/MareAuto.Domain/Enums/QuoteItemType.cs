namespace MareAuto.Domain.Enums;

/// <summary>
/// Natureza da linha do orçamento (DOMINIO §7; RN-12). <c>Discount</c> entra NEGATIVO no total e
/// <c>ThirdParty</c> compõe o <c>ThirdPartyTotal</c> ("Serviços de terceiros"), fora da comissão.
/// </summary>
public enum QuoteItemType
{
    /// <summary>Mão de obra (serviço do catálogo ou avulso).</summary>
    Labor,

    Part,

    /// <summary>Taxa: descarte de óleo, diária de pátio, deslocamento.</summary>
    Fee,

    /// <summary>Desconto como linha própria (RN-13).</summary>
    Discount,

    /// <summary>Serviço terceirizado (retífica, tapeçaria) — ORC-06.</summary>
    ThirdParty,
}
