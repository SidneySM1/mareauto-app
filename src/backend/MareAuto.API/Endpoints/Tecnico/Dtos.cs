using MareAuto.API.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Tecnico;

namespace MareAuto.API.Endpoints.Tecnico;

// ───────────────────────── Buscas prontas ─────────────────────────

/// <summary>Uma busca pronta: um toque leva ao lugar certo (API §26).</summary>
public sealed record BuscaProntaDto(string Tipo, string Rotulo, string Termo, string Url);

/// <summary>O veículo que entrou no termo da busca — a tela repete isto para a pessoa conferir.</summary>
public sealed record VeiculoDaBuscaDto(
    string? Marca,
    string? Familia,
    string? Modelo,
    int? Ano,
    string? Categoria,
    string? CategoriaRotulo);

/// <summary>
/// <c>GET /api/tecnico/buscas</c>. <c>Sistemas</c> vem junto para a tela não manter uma segunda
/// cópia da lista: a fonte é <c>BuscasProntas.Sistemas</c>, e lista duplicada divergiria na primeira
/// vez que alguém acrescentasse "ar-condicionado" num lado só.
/// </summary>
public sealed record BuscasResponse(
    VeiculoDaBuscaDto Veiculo,
    IReadOnlyList<string> Sistemas,
    IReadOnlyList<BuscaProntaDto> Buscas,
    string Buscador,
    IReadOnlyList<OpcaoRotulada> Buscadores);

// ───────────────────────── Acervo ─────────────────────────

/// <summary>Um link do acervo como a tela o lê (API §26).</summary>
public sealed record LinkDoAcervoDto(
    Guid Id,
    string Titulo,
    string Url,
    string Tipo,
    string TipoRotulo,
    string? Marca,
    string? Familia,
    int? AnoDe,
    int? AnoAte,
    string? Categoria,
    string? CategoriaRotulo,
    string? Sistema,
    string? Observacao,
    /// <summary>"Honda · CG 160 · 2016–2020 · elétrica" ou "Qualquer veículo", pronto do servidor.</summary>
    string Alcance,
    int Usos,
    DateTime? UltimoUsoEm,
    bool Ativo,
    DateTime CriadoEm);

/// <summary>Corpo do <c>POST</c> e do <c>PUT</c> de <c>/api/tecnico/links</c>.</summary>
public sealed record LinkRequest(
    string? Titulo,
    string? Url,
    string? Tipo,
    string? Marca = null,
    string? Familia = null,
    int? AnoDe = null,
    int? AnoAte = null,
    string? Categoria = null,
    string? Sistema = null,
    string? Observacao = null,
    /// <summary>Só no <c>PUT</c>: <c>true</c> devolve ao acervo um link que o <c>DELETE</c> tinha tirado.</summary>
    bool? Ativo = null);

/// <summary>
/// Lista do acervo. Além de <c>{items,total,page,pageSize}</c> (API §0), leva o que a tela de gestão
/// precisa para montar os filtros sem uma segunda chamada: os tipos com rótulo, os sistemas e as
/// marcas que REALMENTE existem no acervo desta oficina.
/// </summary>
public sealed record AcervoResponse(
    IReadOnlyList<LinkDoAcervoDto> Items,
    int Total,
    int Page,
    int PageSize,
    IReadOnlyList<OpcaoRotulada> Tipos,
    IReadOnlyList<string> Sistemas,
    IReadOnlyList<string> Marcas);

/// <summary>
/// Par chave/rótulo para seletor de tela. Mesmos nomes de campo que <c>Agenda.OpcaoRotulada</c>
/// (<c>id</c>/<c>rotulo</c>) de propósito: o front tem um componente só para ler isto.
/// </summary>
public sealed record OpcaoRotulada(string Id, string Rotulo);

// ───────────────────────── Tradução de enum ─────────────────────────

/// <summary>
/// Os tipos de link em <b>snake_case</b>, como API §26 os escreve (<c>vista_explodida</c>,
/// <c>procedimento_proprio</c>), e os rótulos pt-BR da interface.
///
/// A conversão mora AQUI, e não na entidade nem na configuração do EF, porque os dois lados têm
/// razão: a coluna do banco guarda o nome C# como toda outra coluna de enum do sistema (CONTEXTO
/// §4.2) e o contrato HTTP é o do documento. O que não podia existir era a conversão em dois lugares
/// — então só este arquivo conhece as duas grafias.
///
/// Os rótulos não estão em <c>Rotulos.&lt;Modulo&gt;.cs</c> como nos outros módulos: esse arquivo é
/// da pasta <c>Common</c>, que não é deste módulo. Está anotado no relatório para o integrador mover.
/// </summary>
public static class TiposDeLink
{
    private static readonly (TechnicalLinkKind Kind, string Api, string Rotulo)[] Tabela =
    [
        (TechnicalLinkKind.Manual, "manual", "Manual de serviço"),
        (TechnicalLinkKind.Diagrama, "diagrama", "Diagrama elétrico"),
        (TechnicalLinkKind.VistaExplodida, "vista_explodida", "Vista explodida"),
        (TechnicalLinkKind.Torque, "torque", "Tabela de torque"),
        (TechnicalLinkKind.Boletim, "boletim", "Boletim técnico"),
        (TechnicalLinkKind.ProcedimentoProprio, "procedimento_proprio", "Procedimento da oficina"),
        (TechnicalLinkKind.Video, "video", "Vídeo"),
        (TechnicalLinkKind.Outro, "outro", "Outro"),
    ];

    /// <summary>Ordem em que os tipos aparecem no seletor — a mesma de API §26.</summary>
    public static IReadOnlyList<OpcaoRotulada> Opcoes { get; } =
        [.. Tabela.Select(t => new OpcaoRotulada(t.Api, t.Rotulo))];

    public static string Api(TechnicalLinkKind kind) =>
        Tabela.First(t => t.Kind == kind).Api;

    public static string Rotulo(TechnicalLinkKind kind) =>
        Tabela.First(t => t.Kind == kind).Rotulo;

    /// <summary>
    /// Lê o tipo do corpo da requisição. Aceita a grafia do contrato (<c>vista_explodida</c>) e
    /// também o nome C# (<c>VistaExplodida</c>): quem chama a API fora da tela quase sempre tenta o
    /// nome do enum primeiro, e recusar isso seria um erro sem nada a aprender.
    /// </summary>
    public static bool TryParse(string? bruto, out TechnicalLinkKind kind)
    {
        kind = TechnicalLinkKind.Outro;
        if (string.IsNullOrWhiteSpace(bruto)) return false;

        var texto = bruto.Trim();
        foreach (var (k, api, _) in Tabela)
        {
            if (texto.Equals(api, StringComparison.OrdinalIgnoreCase) || texto.Equals(k.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                kind = k;
                return true;
            }
        }

        return false;
    }

    /// <summary>Lista do filtro: <c>tipo=diagrama,manual</c>. Vírgula, como o módulo lembretes faz.</summary>
    public static List<TechnicalLinkKind> Lista(string? bruto)
    {
        var tipos = new List<TechnicalLinkKind>();
        if (string.IsNullOrWhiteSpace(bruto)) return tipos;

        foreach (var parte in bruto.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (TryParse(parte, out var kind) && !tipos.Contains(kind))
                tipos.Add(kind);
        }

        return tipos;
    }

    /// <summary>
    /// O tipo de busca pronta na MESMA grafia dos tipos de link, para a tela usar um ícone só: o
    /// botão "Diagrama elétrico" da busca e o link salvo de diagrama são a mesma coisa para quem olha.
    /// </summary>
    public static string DaBusca(BuscasProntas.TipoDeBusca tipo) => tipo switch
    {
        // Os dois de REFERÊNCIA entram como `manual`: para quem olha, "Manual do modelo (PDF)" e
        // "No site da Honda" são manual — o ícone é o mesmo e a diferença está no rótulo.
        BuscasProntas.TipoDeBusca.ManualDoModelo => "manual",
        BuscasProntas.TipoDeBusca.SiteDaMontadora => "manual",
        BuscasProntas.TipoDeBusca.Diagrama => "diagrama",
        // Fusível é diagrama, e é o que a oficina procura mais depois do elétrico geral.
        BuscasProntas.TipoDeBusca.Fusiveis => "diagrama",
        BuscasProntas.TipoDeBusca.VistaExplodida => "vista_explodida",
        BuscasProntas.TipoDeBusca.Manual => "manual",
        BuscasProntas.TipoDeBusca.Torque => "torque",
        BuscasProntas.TipoDeBusca.Video => "video",
        _ => "outro",
    };
}

/// <summary>Monta os DTOs do módulo a partir das entidades.</summary>
public static class TecnicoMapas
{
    public static LinkDoAcervoDto Link(TechnicalLink l) => new(
        l.Id,
        l.Title,
        l.Url,
        TiposDeLink.Api(l.Kind),
        TiposDeLink.Rotulo(l.Kind),
        l.Brand,
        l.ModelFamily,
        l.YearFrom,
        l.YearTo,
        l.Category?.ToString(),
        l.Category is { } c ? Rotulos.Categoria(c) : null,
        l.System,
        l.Notes,
        l.Alcance(),
        l.UsageCount,
        l.LastUsedAt,
        l.IsActive,
        l.CreatedAt);

    public static VeiculoDaBuscaDto Veiculo(BuscasProntas.Veiculo v) => new(
        v.Marca,
        v.Familia,
        v.Modelo,
        v.Ano,
        v.Categoria?.ToString(),
        v.Categoria is { } c ? Rotulos.Categoria(c) : null);

    public static BuscaProntaDto Busca(BuscasProntas.Busca b) =>
        new(TiposDeLink.DaBusca(b.Tipo), b.Rotulo, b.Termo, b.Url);
}
