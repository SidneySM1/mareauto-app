using MareAuto.Domain.Enums;

namespace MareAuto.API.Common;

/// <summary>
/// Rótulos pt-BR do módulo `clientes` (DOMINIO §7). Partial de <see cref="Rotulos"/>; espelhado em
/// <c>src/lib/labels/clientes.ts</c>.
/// </summary>
public static partial class Rotulos
{
    public static string TipoDeCliente(CustomerType tipo) => tipo switch
    {
        CustomerType.Individual => "Pessoa física",
        CustomerType.Company => "Pessoa jurídica",
        _ => tipo.ToString(),
    };

    public static string CanalPreferido(PreferredChannel canal) => canal switch
    {
        PreferredChannel.WhatsApp => "WhatsApp",
        PreferredChannel.Phone => "Telefone",
        PreferredChannel.Email => "E-mail",
        PreferredChannel.None => "Não quer ser contatado",
        _ => canal.ToString(),
    };

    public static string CanalDeConsentimento(ConsentChannel canal) => canal switch
    {
        ConsentChannel.WhatsApp => "WhatsApp",
        ConsentChannel.Email => "E-mail",
        _ => canal.ToString(),
    };

    /// <summary>Texto que o cliente entende, não o jargão da LGPD (vai para a página pública e para o toast).</summary>
    public static string FinalidadeDeConsentimento(ConsentPurpose finalidade) => finalidade switch
    {
        ConsentPurpose.Transactional => "Avisos sobre o serviço",
        ConsentPurpose.Marketing => "Lembretes e sugestões de manutenção",
        _ => finalidade.ToString(),
    };

    public static string OrigemDeConsentimento(ConsentSource origem) => origem switch
    {
        ConsentSource.Registration => "Cadastro",
        ConsentSource.CheckIn => "Check-in assinado",
        ConsentSource.PublicLink => "Link enviado ao cliente",
        ConsentSource.Reception => "Recepção",
        ConsentSource.Import => "Importação",
        ConsentSource.Inbound => "Resposta no WhatsApp",
        _ => origem.ToString(),
    };

    /// <summary>Origem do cadastro (CLI-01): valores livres, mas estes são os sugeridos pela interface.</summary>
    public static readonly IReadOnlyList<string> OrigensDeCliente =
        ["Indicação", "Google", "Passante", "Radar", "Outro"];
}
