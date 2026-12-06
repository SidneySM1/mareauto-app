namespace MareAuto.Domain.Enums;

/// <summary>
/// Onde o consentimento (ou o opt-out) foi coletado — é a evidência exigida pela LGPD (CLI-03).
/// <see cref="Registration"/> cadastro na recepção · <see cref="CheckIn"/> termo assinado no check-in
/// (<c>AcceptanceRecord</c>) · <see cref="PublicLink"/> página <c>/p/optout/{token}</c> ·
/// <see cref="Reception"/> pedido verbal registrado por alguém da equipe ·
/// <see cref="Import"/> planilha · <see cref="Inbound"/> palavra SAIR/PARAR no WhatsApp.
/// </summary>
public enum ConsentSource
{
    Registration,
    CheckIn,
    PublicLink,
    Reception,
    Import,
    Inbound,
}
