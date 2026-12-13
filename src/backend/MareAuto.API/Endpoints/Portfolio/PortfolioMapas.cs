using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Services.Catalog;
using MareAuto.Infrastructure.Services.Portfolio;
using MareAuto.Infrastructure.Services.Storage;

namespace MareAuto.API.Endpoints.Portfolio;

/// <summary>
/// Entidade → DTO num lugar só. A tela do criador e a página pública leem o MESMO catálogo, então o
/// agrupamento, o preço e o telefone são calculados aqui uma vez — e não duas, divergindo em algum
/// dia de pressa.
///
/// Três decisões moram aqui, e não no endpoint:
/// <list type="bullet">
///   <item><b>preço é omissão, não ocultação</b>: sem <c>ShowPrices</c>, <c>Preco</c> sai
///   <c>null</c> do backend. "O front esconde" é o desenho que vaza a tabela de preços de uma
///   oficina no primeiro DevTools aberto;</item>
///   <item><b>a capa é URL ASSINADA</b>: <c>&lt;img src&gt;</c> não manda <c>Authorization</c>, e a
///   chave de storage crua volta 404 mostrando a silhueta do fallback — o bug que
///   <see cref="ImagemDoCarro"/> documenta e que já aconteceu neste projeto;</item>
///   <item><b>o WhatsApp é E.164</b>, pelo mesmo <see cref="Telefone"/> do resto do sistema, com a
///   escada vitrine → filial → oficina. Montar o <c>wa.me</c> com
///   <c>replace(/\D/g, "")</c> no front erra todo número sem o país.</item>
/// </list>
/// </summary>
public static class PortfolioMapas
{
    /// <summary>
    /// Validade da URL da capa. Longa de propósito: a página pública é compartilhada em WhatsApp e
    /// Instagram e fica aberta em aba por horas; a assinatura de 1 hora do padrão expiraria com o
    /// visitante ainda na página, e a capa viraria um retângulo cinza sem explicação.
    /// </summary>
    public static readonly TimeSpan ValidadeDaCapa = TimeSpan.FromDays(7);

    /// <summary>Categoria de serviço sem categoria no catálogo — a vitrine não mostra grupo sem nome.</summary>
    public const string CategoriaSemNome = "Outros serviços";

    // ───────────────────────── público (sem login) ─────────────────────────

    /// <summary>A página pública inteira. Nada de cliente, veículo, OS ou valor faturado entra aqui.</summary>
    public static PortfolioPublico Publico(VitrineDaOficina v, IFileStorage storage)
    {
        var categorias = Categorias(v.Servicos, v.Vitrine.ShowPrices, v.ValorHora);
        var telefoneDaFilial = v.Filial?.Phone;
        var telefone = Tem(telefoneDaFilial) ? telefoneDaFilial : v.Tenant.Phone;

        return new PortfolioPublico(
            v.Tenant.NomeExibicao,
            // Nome da filial só quando a vitrine é DE uma filial: numa oficina de endereço único o
            // rótulo "Matriz" ao lado do nome só confunde.
            v.Filial?.Name,
            EnderecoDeArquivo.Estavel(v.Tenant.LogoUrl),
            CapaUrl(storage, v.Vitrine),
            v.Vitrine.Headline,
            v.Vitrine.About,
            v.Vitrine.Highlights,
            v.Vitrine.Hours,
            Telefone.Formatar(telefone),
            Whatsapp(v),
            Endereco(v),
            v.Vitrine.ShowPrices,
            categorias,
            categorias.Sum(c => c.Servicos.Count));
    }

    /// <summary>
    /// O número do botão de contato, em E.164: o da vitrine, senão o da filial, senão o da oficina.
    /// <c>null</c> quando nenhum dos três é um telefone brasileiro plausível — melhor não ter botão
    /// que ter um botão que abre o WhatsApp num número inexistente.
    /// </summary>
    public static string? Whatsapp(VitrineDaOficina v) =>
        Telefone.Normalizar(v.Vitrine.WhatsappNumber)
        ?? Telefone.Normalizar(v.Filial?.Phone)
        ?? Telefone.Normalizar(v.Tenant.Phone);

    /// <summary>
    /// Endereço da filial da vitrine e, sem filial, o da oficina. <c>null</c> quando não há nem
    /// rua nem cidade: um cartão de endereço vazio na página é pior que endereço nenhum.
    /// </summary>
    public static EnderecoPublico? Endereco(VitrineDaOficina v)
    {
        var (rua, numero, complemento, bairro, cidade, estado, cep) = v.Filial is { } f
            ? (f.Street, f.Number, f.Complement, f.District, f.City, f.State, f.ZipCode)
            : (v.Tenant.Street, v.Tenant.Number, v.Tenant.Complement, v.Tenant.District,
               v.Tenant.City, v.Tenant.State, v.Tenant.ZipCode);

        var logradouro = string.Join(", ", new[] { rua, numero }.Where(Tem));
        var linha = string.Join(" — ", new[] { logradouro, complemento, bairro }.Where(Tem));

        if (!Tem(linha) && !Tem(cidade)) return null;
        return new EnderecoPublico(Tem(linha) ? linha : null, Vazio(cidade), Vazio(estado), Vazio(cep));
    }

    /// <summary>
    /// Capa assinada pelo <see cref="IFileStorage"/>; <c>null</c> quando a oficina não subiu uma (a
    /// página cai no fundo da marca).
    /// </summary>
    public static string? CapaUrl(IFileStorage storage, PortfolioSettings vitrine) =>
        string.IsNullOrWhiteSpace(vitrine.CoverStorageKey)
            ? null
            : storage.GetUrl(vitrine.CoverStorageKey, ValidadeDaCapa);

    /// <summary>
    /// Serviços agrupados pela categoria do catálogo. Categoria sem serviço visível NÃO aparece —
    /// um título de seção com nada embaixo faz a oficina parecer vazia justamente onde ela quis
    /// esconder algo. Dentro de cada grupo vale a ordem do catálogo (<c>SortOrder</c>, depois nome),
    /// e os grupos seguem a mesma ordem, pelo primeiro serviço de cada um: a oficina arruma a
    /// vitrine arrumando o catálogo, sem uma segunda tela de ordenação.
    /// </summary>
    public static IReadOnlyList<CategoriaDoPortfolio> Categorias(
        IReadOnlyList<ServiceCatalogItem> servicos, bool mostraPrecos, decimal valorHora) =>
        servicos
            .Select((s, posicao) => (s, posicao))
            .GroupBy(x => NomeDaCategoria(x.s.Category), StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Min(x => x.posicao))
            .Select(g => new CategoriaDoPortfolio(
                NomeDaCategoria(g.First().s.Category),
                g.Select(x => Servico(x.s, mostraPrecos, valorHora)).ToList()))
            .ToList();

    /// <summary>
    /// Um serviço na vitrine. <c>Preco</c> só existe com <c>ShowPrices</c>: preço de catálogo é
    /// ponto de partida de orçamento e, publicado sem contexto, vira promessa.
    /// </summary>
    public static ServicoDoPortfolio Servico(ServiceCatalogItem s, bool mostraPrecos, decimal valorHora) =>
        new(s.Id,
            s.Name,
            string.IsNullOrWhiteSpace(s.Description) ? null : s.Description,
            mostraPrecos ? CatalogPricing.PrecoDoServico(s, valorHora) : null,
            s.StandardMinutes > 0 ? s.StandardMinutes : null,
            s.WarrantyDays,
            s.WarrantyKm);

    // ───────────────────────── criador (com login) ─────────────────────────

    /// <summary>
    /// A vitrine no criador, com o catálogo inteiro ao lado. O catálogo listado é só o ATIVO:
    /// oferecer "esconder" um serviço que já não aparece em lugar nenhum é dar à oficina um
    /// interruptor que não acende nada.
    /// </summary>
    public static PortfolioEditavel Editavel(
        PortfolioSettings p, string? filialNome, IReadOnlyList<ServiceCatalogItem> catalogo,
        decimal valorHora, string urlPublica, IFileStorage storage)
    {
        var categoriasOcultas = new HashSet<string>(
            p.CategoriesHidden.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()),
            StringComparer.OrdinalIgnoreCase);
        var servicosOcultos = new HashSet<Guid>(p.ServiceIdsHidden);

        return new PortfolioEditavel(
            p.Id,
            p.BranchId,
            filialNome,
            p.Slug,
            p.IsPublished,
            p.Headline,
            p.About,
            CapaUrl(storage, p),
            p.ShowPrices,
            p.Highlights,
            p.Hours,
            // Na tela, o número aparece formatado; o que vai para o `wa.me` é o E.164 da rota pública.
            p.WhatsappNumber is { Length: > 0 } ? Telefone.Formatar(p.WhatsappNumber) : null,
            catalogo
                .GroupBy(s => NomeDaCategoria(s.Category), StringComparer.OrdinalIgnoreCase)
                .Select(g => new CategoriaEditavel(
                    NomeDaCategoria(g.First().Category),
                    g.Count(),
                    !categoriasOcultas.Contains(NomeDaCategoria(g.First().Category))))
                .OrderBy(c => c.Nome, StringComparer.CurrentCulture)
                .ToList(),
            catalogo
                .Select(s => new ServicoEditavel(
                    s.Id,
                    s.Name,
                    NomeDaCategoria(s.Category),
                    CatalogPricing.PrecoDoServico(s, valorHora),
                    // Só o interruptor DO SERVIÇO: o da categoria é a outra lista, e misturar os
                    // dois deixaria a tela sem como dizer POR QUE o serviço está fora.
                    !servicosOcultos.Contains(s.Id)))
                .ToList(),
            urlPublica,
            p.ViewCount,
            p.LastViewedAt);
    }

    /// <summary>Linha de <c>GET /api/portfolio</c>. <c>Servicos</c> é quanto a página MOSTRA hoje.</summary>
    public static PortfolioNaLista NaLista(
        PortfolioSettings p, string? filialNome, int servicosVisiveis, string urlPublica) =>
        new(p.Id, p.BranchId, filialNome, p.Slug, p.IsPublished, servicosVisiveis, p.ViewCount, urlPublica);

    // ───────────────────────── apoio ─────────────────────────

    private static string NomeDaCategoria(string? categoria) =>
        string.IsNullOrWhiteSpace(categoria) ? CategoriaSemNome : categoria.Trim();

    private static bool Tem(string? valor) => !string.IsNullOrWhiteSpace(valor);

    private static string? Vazio(string? valor) => Tem(valor) ? valor!.Trim() : null;
}
