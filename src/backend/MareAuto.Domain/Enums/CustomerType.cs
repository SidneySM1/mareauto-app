namespace MareAuto.Domain.Enums;

/// <summary>
/// Pessoa física ou jurídica (DOMINIO §7). Decide qual documento é exigido (CPF x CNPJ),
/// se há razão social/nome fantasia e se a ficha mostra a aba de contatos.
/// Rótulos pt-BR em <c>MareAuto.API.Common.Rotulos.TipoDeCliente</c>.
/// </summary>
public enum CustomerType
{
    Individual,
    Company,
}
