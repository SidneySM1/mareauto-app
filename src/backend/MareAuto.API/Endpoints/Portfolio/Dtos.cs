namespace MareAuto.API.Endpoints.Portfolio;

// ───────────────────────── Público (sem login) ─────────────────────────

/// <summary>Endereço como a vitrine mostra: uma linha pronta e as partes, para quem quiser montar mapa.</summary>
public sealed record EnderecoPublico(string? Linha, string? Cidade, string? Estado, string? Cep);

/// <summary>
/// Um serviço na vitrine. <paramref name="Preco"/> só vem quando a oficina ligou
/// <c>ShowPrices</c> — não é o front que decide esconder, é o backend que não manda.
/// </summary>
public sealed record ServicoDoPortfolio(
    Guid Id,
    string Nome,
    string? Descricao,
    decimal? Preco,
    int? TempoMinutos,
    int? GarantiaDias,
    int? GarantiaKm);

/// <summary>Serviços agrupados pela categoria do catálogo (Motor, Freios, Suspensão…).</summary>
public sealed record CategoriaDoPortfolio(string Nome, IReadOnlyList<ServicoDoPortfolio> Servicos);

/// <summary>
/// Resposta de <c>GET /api/public/portfolio/{idOuSlug}</c>.
///
/// Note o que NÃO está aqui: nada de cliente, veículo, OS ou valor faturado. Esta é a única
/// resposta do sistema que qualquer pessoa na internet pode pedir, e ela só sabe falar do que a
/// oficina VENDE.
/// </summary>
public sealed record PortfolioPublico(
    string Oficina,
    // Nome da filial; nulo quando a oficina tem endereço único.
    string? Filial,
    string? LogoUrl,
    string? CapaUrl,
    string? Headline,
    string? Sobre,
    IReadOnlyList<string> Destaques,
    string? Horarios,
    string? Telefone,
    // Em E.164, pronto para `https://wa.me/{numero}`; nulo = a oficina não tem WhatsApp.
    string? Whatsapp,
    EnderecoPublico? Endereco,
    bool MostraPrecos,
    IReadOnlyList<CategoriaDoPortfolio> Categorias,
    // Quantos serviços ao todo — o cabeçalho usa ("38 serviços").
    int TotalDeServicos);

// ───────────────────────── Criador (com login) ─────────────────────────

/// <summary>Uma categoria do catálogo como o criador a mostra, para a oficina ligar e desligar.</summary>
public sealed record CategoriaEditavel(string Nome, int Servicos, bool Visivel);

/// <summary>Um serviço do catálogo no criador.</summary>
public sealed record ServicoEditavel(Guid Id, string Nome, string Categoria, decimal Preco, bool Visivel);

/// <summary>
/// Resposta de <c>GET /api/portfolio</c> e <c>GET /api/portfolio/{id}</c>: a vitrine de uma filial,
/// com o catálogo inteiro ao lado para a oficina escolher o que esconder.
/// </summary>
public sealed record PortfolioEditavel(
    Guid Id,
    Guid? FilialId,
    string? FilialNome,
    string Slug,
    bool Publicado,
    string? Headline,
    string? Sobre,
    string? CapaUrl,
    bool MostraPrecos,
    IReadOnlyList<string> Destaques,
    string? Horarios,
    string? Whatsapp,
    IReadOnlyList<CategoriaEditavel> Categorias,
    IReadOnlyList<ServicoEditavel> Servicos,
    // URL completa para copiar e mandar no WhatsApp.
    string UrlPublica,
    int Visualizacoes,
    DateTime? UltimaVisualizacaoEm);

/// <summary>Item de <c>GET /api/portfolio</c> quando a oficina é multifilial.</summary>
public sealed record PortfolioNaLista(
    Guid Id,
    Guid? FilialId,
    string? FilialNome,
    string Slug,
    bool Publicado,
    int Servicos,
    int Visualizacoes,
    string UrlPublica);

/// <summary>Corpo de <c>PUT /api/portfolio/{id}</c>. Campo ausente = não mexe.</summary>
public sealed record SalvarPortfolioRequest(
    string? Slug,
    string? Headline,
    string? Sobre,
    bool? MostraPrecos,
    IReadOnlyList<string>? Destaques,
    string? Horarios,
    string? Whatsapp,
    IReadOnlyList<string>? CategoriasOcultas,
    IReadOnlyList<Guid>? ServicosOcultos);

/// <summary>Corpo de <c>POST /api/portfolio/{id}/publicar</c>.</summary>
public sealed record PublicarPortfolioRequest(bool Publicado);
