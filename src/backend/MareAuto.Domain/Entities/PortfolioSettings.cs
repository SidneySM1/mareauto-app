using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// A vitrine pública da oficina (`/port/{slug}`), montada a partir do CATÁLOGO ATIVO.
/// </summary>
/// <remarks>
/// O conteúdo não é digitado duas vezes: a lista de serviços é o próprio catálogo, filtrado por
/// <c>IsActive</c>. Serviço novo entra sozinho na vitrine, serviço desativado sai sozinho — que é a
/// única forma de a página continuar verdadeira seis meses depois, quando ninguém lembra que ela
/// existe. O que a oficina escreve aqui é só o que o catálogo não sabe: o texto de abertura, os
/// destaques, o horário e o que ela prefere NÃO mostrar.
///
/// POR ISSO AS LISTAS SÃO DE EXCLUSÃO (<see cref="ServicosOcultos"/>, <see cref="CategoriasOcultas"/>)
/// e não de inclusão. Uma lista de inclusão congela a vitrine no dia em que foi montada: os dez
/// serviços cadastrados depois ficam invisíveis, sem nada na tela dizendo que ficaram.
///
/// UMA LINHA POR FILIAL quando a oficina é multifilial (<c>TenantSettings.MultiBranchEnabled</c>),
/// porque endereço, telefone e horário são da filial — e o cliente que procura a oficina procura
/// a que fica perto dele. Com filial única, <see cref="BranchId"/> é nulo e existe uma linha só.
/// </remarks>
public class PortfolioSettings : TenantEntity
{
    /// <summary>Filial dona desta vitrine; nulo = oficina de endereço único.</summary>
    public Guid? BranchId { get; set; }

    /// <summary>
    /// O que vai na URL (`/port/{slug}`). Minúsculo, sem acento, com hífen.
    ///
    /// É ele que o cliente recebe no WhatsApp e cola no navegador, então muda pouco e nunca
    /// sozinho: trocar o slug QUEBRA todo link já enviado, e quem enviou não fica sabendo. A rota
    /// pública também resolve por id justamente para um slug trocado não deixar ninguém na mão.
    /// </summary>
    public string Slug { get; set; } = string.Empty;

    /// <summary>
    /// Fora do ar até alguém dizer o contrário. Uma vitrine entra no mundo com o texto padrão e os
    /// preços que a oficina ainda não revisou; publicar é decisão, não consequência de existir.
    /// </summary>
    public bool IsPublished { get; set; }

    /// <summary>Primeira linha da página, grande ("Mecânica completa no Mucuripe").</summary>
    public string? Headline { get; set; }

    /// <summary>Um ou dois parágrafos sobre a oficina.</summary>
    public string? About { get; set; }

    /// <summary>Chave no storage da imagem de capa; nulo = fundo da marca.</summary>
    public string? CoverStorageKey { get; set; }

    /// <summary>
    /// Mostrar o preço de cada serviço. PADRÃO DESLIGADO, e isso é uma decisão, não timidez:
    /// preço de catálogo é ponto de partida de orçamento, e publicado sem contexto vira promessa.
    /// A oficina liga quando o catálogo dela estiver em dia.
    /// </summary>
    public bool ShowPrices { get; set; }

    /// <summary>Até seis frases curtas ("Garantia de 90 dias", "Peça original").</summary>
    public string[] Highlights { get; set; } = [];

    /// <summary>Categorias do catálogo que não aparecem na vitrine.</summary>
    public string[] CategoriesHidden { get; set; } = [];

    /// <summary>Serviços avulsos que não aparecem, mesmo com a categoria visível.</summary>
    public Guid[] ServiceIdsHidden { get; set; } = [];

    /// <summary>Horário de funcionamento, texto livre ("Seg a sex, 8h às 18h · Sáb, 8h às 12h").</summary>
    public string? Hours { get; set; }

    /// <summary>
    /// WhatsApp do botão de contato, em E.164. Nulo = usa o telefone da filial e, sem ele, o da
    /// oficina — a vitrine sem caminho de volta não serve para nada.
    /// </summary>
    public string? WhatsappNumber { get; set; }

    /// <summary>Quantas vezes a página pública foi aberta. Serve para a oficina saber se divulgar adianta.</summary>
    public int ViewCount { get; set; }

    /// <summary>Última abertura da página pública.</summary>
    public DateTime? LastViewedAt { get; set; }

    /// <summary>Máximo de destaques aceitos — acima disso a página vira lista, e lista não destaca nada.</summary>
    public const int MaximoDeDestaques = 6;
}
