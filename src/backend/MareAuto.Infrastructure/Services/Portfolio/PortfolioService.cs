using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace MareAuto.Infrastructure.Services.Portfolio;

/// <summary>Corpo do <c>PUT /api/portfolio/{id}</c> já do lado do serviço. Campo nulo não muda nada.</summary>
/// <remarks>
/// <c>Whatsapp</c> tem três estados, e os três importam: nulo = não mexe; vazio = LIMPAR (a vitrine
/// volta a cair no telefone da filial); preenchido = trocar. Sem o estado "vazio" não haveria como
/// desfazer um número digitado errado a não ser digitando outro.
/// </remarks>
public sealed record EdicaoDoPortfolio(
    string? Slug = null,
    string? Headline = null,
    string? Sobre = null,
    bool? MostraPrecos = null,
    IReadOnlyList<string>? Destaques = null,
    string? Horarios = null,
    string? Whatsapp = null,
    IReadOnlyList<string>? CategoriasOcultas = null,
    IReadOnlyList<Guid>? ServicosOcultos = null);

/// <summary>Resultado de uma escrita: a vitrine salva ou o erro, já com status e código da API §0.</summary>
public sealed class ResultadoDoPortfolio
{
    public PortfolioSettings? Vitrine { get; init; }
    public string? Erro { get; init; }
    public string? Codigo { get; init; }
    public int Status { get; init; } = 200;
    public Dictionary<string, string> Campos { get; init; } = [];

    public bool Ok => Erro is null;

    public static ResultadoDoPortfolio Certo(PortfolioSettings vitrine) => new() { Vitrine = vitrine };

    public static ResultadoDoPortfolio Validacao(Dictionary<string, string> campos) =>
        new() { Erro = "Confira os campos destacados.", Codigo = "validacao", Status = 400, Campos = campos };

    public static ResultadoDoPortfolio NaoEncontrado() =>
        new() { Erro = "Vitrine não encontrada.", Codigo = "nao_encontrado", Status = 404 };

    /// <summary>
    /// Slug já usado por outra vitrine da MESMA oficina. É 409 e não 400 porque não há nada de
    /// errado com o que a pessoa digitou — o endereço só já tem dono.
    /// </summary>
    public static ResultadoDoPortfolio SlugEmUso() =>
        new()
        {
            Erro = "Este endereço já é de outra vitrine desta oficina. Escolha outro.",
            Codigo = "conflito_unicidade",
            Status = 409,
        };
}

/// <summary>A vitrine pública resolvida: tudo que a página precisa, num objeto só, recortado no tenant.</summary>
public sealed record VitrineDaOficina(
    PortfolioSettings Vitrine,
    Tenant Tenant,
    Branch? Filial,
    IReadOnlyList<ServiceCatalogItem> Servicos,
    decimal ValorHora);

/// <summary>
/// O módulo <c>portfolio</c> do lado do banco: pega-ou-cria a vitrine de cada filial, valida a
/// edição, resolve quem é a vitrine de <c>/api/public/portfolio/{idOuSlug}</c> e devolve a lista de
/// serviços que ela mostra.
///
/// DUAS COISAS QUE ESTE SERVIÇO NÃO FAZ, de propósito:
/// <list type="bullet">
///   <item><b>não guarda a lista de serviços da vitrine</b>. A vitrine É o catálogo ativo menos o
///   que a oficina escondeu (ver <see cref="PortfolioSettings"/>): serviço novo entra sozinho,
///   serviço desativado sai sozinho. Uma cópia aqui começaria a mentir no primeiro cadastro;</item>
///   <item><b>não conta visitas</b>. Isso é do <see cref="ContadorDeVisitasDoPortfolio"/>, fora do
///   caminho da resposta.</item>
/// </list>
///
/// O CUIDADO QUE VALE POR TODO O ARQUIVO: a rota pública é anônima, então NÃO há <c>tenant_id</c>
/// nos claims e o filtro global do <c>AppDbContext</c> está DESLIGADO. Toda consulta daqui usa
/// <c>IgnoreQueryFilters()</c> e, no mesmo <c>Where</c>, o <c>TenantId</c> explícito da vitrine
/// encontrada. Esquecer a segunda metade não dá erro nenhum: a página sobe mostrando o catálogo de
/// outra oficina.
/// </summary>
public sealed class PortfolioService
{
    private readonly AppDbContext _db;
    private readonly IActivityLogger _log;
    private readonly IConfiguration _cfg;

    public PortfolioService(AppDbContext db, IActivityLogger log, IConfiguration cfg)
    {
        _db = db;
        _log = log;
        _cfg = cfg;
    }

    /// <summary>Entidade registrada no <c>ActivityLog</c> (FUN-05).</summary>
    public const string Entidade = nameof(PortfolioSettings);

    /// <summary>Valor-hora de reserva quando a oficina não tem <c>TenantSettings</c> (DOMINIO §2.2).</summary>
    private const decimal ValorHoraDeReserva = 120.00m;

    /// <summary>Teto das listas de exclusão — elas vêm de fora, e o corpo do PUT não manda em tudo.</summary>
    private const int TetoDaListaDeExclusao = 300;

    /// <summary>Tamanho de um destaque: é frase curta ("Garantia de 90 dias"), não parágrafo.</summary>
    public const int MaximoDoDestaque = 60;

    /// <summary>Base do front (<c>App:BaseUrl</c>), sem barra no fim — igual ao <c>OsLinks</c>.</summary>
    public string BaseDoFront => (_cfg["App:BaseUrl"] ?? "http://localhost:5173").TrimEnd('/');

    /// <summary>A URL que a oficina copia e manda no WhatsApp.</summary>
    public string UrlPublica(string slug) => $"{BaseDoFront}/port/{slug}";

    // ═════════════════════════════ Rota pública ═════════════════════════════

    /// <summary>
    /// A vitrine de <c>{idOuSlug}</c>, ou <c>null</c> quando não existe, não está publicada ou a
    /// oficina está inativa. OS TRÊS CASOS DEVOLVEM <c>null</c> de propósito: o endpoint responde
    /// um 404 só, com a mesma frase, senão a rota vira sonda — quem variasse a URL descobriria
    /// quais oficinas existem e quais ainda não publicaram.
    ///
    /// A ordem de resolução é a combinada: slug da vitrine, id da filial, slug da oficina, id da
    /// oficina. O slug vem primeiro porque é o que a oficina divulga; os ids existem para um slug
    /// trocado não deixar na mão quem já tinha recebido o link.
    /// </summary>
    public async Task<VitrineDaOficina?> PublicaAsync(string? idOuSlug, CancellationToken ct)
    {
        var chave = idOuSlug?.Trim();
        // Teto defensivo: o valor vem da URL e nada aqui precisa de mais que um slug ou um Guid.
        if (string.IsNullOrEmpty(chave) || chave.Length > 100) return null;

        var vitrine = await ResolverAsync(chave, ct);
        if (vitrine is null || !vitrine.IsPublished) return null;

        var tenant = await _db.Tenants.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == vitrine.TenantId, ct);
        if (tenant is null || !tenant.IsActive) return null;

        // `TenantId` no mesmo Where do `Id`: a filial é de ONDE a vitrine diz, não de qualquer
        // oficina que tenha uma linha com este id.
        var filial = vitrine.BranchId is { } filialId
            ? await _db.Branches.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(b => b.Id == filialId && b.TenantId == vitrine.TenantId, ct)
            : null;

        return new VitrineDaOficina(
            vitrine,
            tenant,
            filial,
            await ServicosVisiveisAsync(vitrine, ct),
            await ValorHoraAsync(vitrine.TenantId, ct));
    }

    private async Task<PortfolioSettings?> ResolverAsync(string chave, CancellationToken ct)
    {
        var vitrines = _db.PortfolioSettings.IgnoreQueryFilters().AsNoTracking();

        // 1. O slug da própria vitrine. Ele é único por TENANT, não no mundo (índice
        //    `(tenant_id, slug)`): duas oficinas podem escolher "mare" e nenhuma está errada. Com
        //    empate, a PUBLICADA vence e, entre publicadas, a mais antiga — determinístico de
        //    propósito, para o link enviado ontem não mudar de dono amanhã.
        var porSlug = await vitrines
            .Where(p => p.Slug == chave)
            .OrderByDescending(p => p.IsPublished)
            .ThenBy(p => p.CreatedAt)
            .ThenBy(p => p.Id)
            .FirstOrDefaultAsync(ct);
        if (porSlug is not null) return porSlug;

        // Slug e Guid não se confundem: o que não parseia como Guid só pode ser slug de oficina.
        if (!Guid.TryParse(chave, out var id))
        {
            var tenantDoSlug = await _db.Tenants.IgnoreQueryFilters().AsNoTracking()
                .Where(t => t.Slug == chave)
                .Select(t => (Guid?)t.Id)
                .FirstOrDefaultAsync(ct);
            return tenantDoSlug is { } tid ? await DaOficinaAsync(tid, ct) : null;
        }

        // 2. Id da filial: a vitrine daquela filial e, se ela não tiver uma própria, a da oficina.
        //    Abrir a da oficina é melhor que um 404 — o cliente chegou procurando ESTA oficina.
        var filial = await _db.Branches.IgnoreQueryFilters().AsNoTracking()
            .Where(b => b.Id == id)
            .Select(b => new { b.Id, b.TenantId })
            .FirstOrDefaultAsync(ct);
        if (filial is not null)
            return await vitrines.FirstOrDefaultAsync(p => p.TenantId == filial.TenantId && p.BranchId == filial.Id, ct)
                   ?? await DaOficinaAsync(filial.TenantId, ct);

        // 4. Id da oficina.
        return await DaOficinaAsync(id, ct);
    }

    /// <summary>
    /// A vitrine "da oficina" quando a chave aponta para o tenant e não para uma filial: a de
    /// <c>BranchId == null</c> (o caso de endereço único, que é o de todo mundo hoje) e, na
    /// multifilial, a primeira publicada — lista de filiais é tela de outro produto, e um 404 aqui
    /// seria pior do que abrir a vitrine principal.
    /// </summary>
    private Task<PortfolioSettings?> DaOficinaAsync(Guid tenantId, CancellationToken ct) =>
        _db.PortfolioSettings.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.TenantId == tenantId)
            .OrderByDescending(p => p.IsPublished)
            .ThenBy(p => p.BranchId == null ? 0 : 1)
            .ThenBy(p => p.CreatedAt)
            .FirstOrDefaultAsync(ct);

    /// <summary>
    /// Os serviços que a vitrine mostra: o catálogo ATIVO da oficina menos as categorias e os
    /// serviços que ela escondeu. Ordenado por <c>SortOrder</c> e depois <c>Name</c>, que é a ordem
    /// em que a oficina arrumou o catálogo dela.
    ///
    /// As duas exclusões são aplicadas em memória, e não no SQL, porque <c>CategoriesHidden</c> e
    /// <c>ServiceIdsHidden</c> são colunas de ARRAY da própria vitrine — fora do PostgreSQL elas
    /// viram JSON, e um <c>Contains</c> sobre elas não traduz. O catálogo de uma oficina tem dezenas
    /// de linhas; a tela do criador carrega ele inteiro de qualquer jeito.
    /// </summary>
    public async Task<IReadOnlyList<ServiceCatalogItem>> ServicosVisiveisAsync(
        PortfolioSettings vitrine, CancellationToken ct) =>
        // `TenantId` EXPLÍCITO junto do `IgnoreQueryFilters` (dentro do CatalogoAtivoAsync). É a
        // linha mais importante do módulo: sem ela a vitrine de uma oficina lista o catálogo de
        // todas, e o teste `A_vitrine_de_uma_oficina_nao_mostra_servico_de_outra` existe só por ela.
        Visiveis(vitrine, await CatalogoAtivoAsync(vitrine.TenantId, ct));

    /// <summary>
    /// As exclusões aplicadas sobre um catálogo já lido. Separado da consulta porque a tela de lista
    /// mostra várias vitrines da MESMA oficina: o catálogo é um só, e lê-lo uma vez por vitrine
    /// seria repetir a mesma consulta pelo número de filiais.
    /// </summary>
    public static IReadOnlyList<ServiceCatalogItem> Visiveis(
        PortfolioSettings vitrine, IReadOnlyList<ServiceCatalogItem> catalogoAtivo)
    {
        var ocultos = new HashSet<Guid>(vitrine.ServiceIdsHidden);
        var categoriasOcultas = new HashSet<string>(
            vitrine.CategoriesHidden.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()),
            StringComparer.OrdinalIgnoreCase);

        return catalogoAtivo
            .Where(s => !ocultos.Contains(s.Id))
            .Where(s => !categoriasOcultas.Contains((s.Category ?? string.Empty).Trim()))
            .ToList();
    }

    /// <summary>Catálogo ativo da oficina, na ordem da vitrine e do criador.</summary>
    public async Task<IReadOnlyList<ServiceCatalogItem>> CatalogoAtivoAsync(Guid tenantId, CancellationToken ct) =>
        await _db.ServiceCatalogItems.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.IsActive)
            .OrderBy(s => s.SortOrder)
            .ThenBy(s => s.Name)
            .ToListAsync(ct);

    /// <summary>Valor-hora da oficina, que fecha o preço do serviço cobrado por hora (DOMINIO §2.2).</summary>
    public async Task<decimal> ValorHoraAsync(Guid tenantId, CancellationToken ct) =>
        await _db.TenantSettings.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.TenantId == tenantId)
            .Select(s => (decimal?)s.DefaultHourlyRate)
            .FirstOrDefaultAsync(ct) ?? ValorHoraDeReserva;

    // ═════════════════════════════ Criador (com login) ═════════════════════════════

    /// <summary>
    /// As vitrines da oficina, CRIANDO SOB DEMANDA as que faltam: uma por filial ativa quando
    /// <c>TenantSettings.MultiBranchEnabled</c>, senão uma só com <c>BranchId</c> nulo.
    ///
    /// Criar aqui, e não no provisionamento, é o que faz a tela funcionar para quem já tinha a
    /// oficina cadastrada antes deste módulo existir — e para quem abre uma filial nova depois. A
    /// linha nasce FORA DO AR (padrão da entidade): aparecer na lista não publica nada.
    /// </summary>
    public async Task<IReadOnlyList<PortfolioSettings>> ListarAsync(Guid tenantId, CancellationToken ct)
    {
        var existentes = await MinhasAsync(tenantId, ct);

        var multifilial = await _db.TenantSettings.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.TenantId == tenantId)
            .Select(s => (bool?)s.MultiBranchEnabled)
            .FirstOrDefaultAsync(ct) ?? false;

        var tenant = await _db.Tenants.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        var baseDoSlug = string.IsNullOrWhiteSpace(tenant?.Slug) ? tenant?.NomeExibicao : tenant.Slug;

        var usados = existentes.Select(p => p.Slug).ToList();
        var novas = new List<PortfolioSettings>();

        if (multifilial)
        {
            var filiais = await _db.Branches.IgnoreQueryFilters().AsNoTracking()
                .Where(b => b.TenantId == tenantId && b.IsActive)
                .OrderByDescending(b => b.IsDefault)
                .ThenBy(b => b.Name)
                .ToListAsync(ct);

            foreach (var filial in filiais.Where(f => existentes.All(p => p.BranchId != f.Id)))
            {
                var slug = SlugDoPortfolio.Livre(usados, $"{baseDoSlug}-{filial.Name}", filial.Name);
                usados.Add(slug);
                novas.Add(Nova(tenantId, filial.Id, slug));
            }
        }
        else if (existentes.All(p => p.BranchId is not null))
        {
            // Oficina de endereço único sem a vitrine de `BranchId` nulo. O `All` cobre o caso de
            // ela ter desligado a multifilial depois: as vitrines de filial seguem no banco (nada é
            // apagado) e a da oficina passa a existir ao lado delas.
            novas.Add(Nova(tenantId, null, SlugDoPortfolio.Livre(usados, baseDoSlug)));
        }

        if (novas.Count == 0) return existentes;

        _db.PortfolioSettings.AddRange(novas);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Duas abas abriram a tela no mesmo instante e o índice único recusou a segunda leva. O
            // estado certo já está no banco: descarta o que ia inserir e lê de novo.
            foreach (var nova in novas) _db.Entry(nova).State = EntityState.Detached;
        }

        return await MinhasAsync(tenantId, ct);
    }

    private static PortfolioSettings Nova(Guid tenantId, Guid? filialId, string slug) => new()
    {
        TenantId = tenantId,
        BranchId = filialId,
        Slug = slug,
        // Sem headline, sem texto, sem destaque e sem preço: a vitrine nasce em branco e fora do ar,
        // porque publicar é decisão da oficina com o catálogo dela já revisado.
        IsPublished = false,
        ShowPrices = false,
    };

    /// <summary>Vitrines já existentes da oficina, na ordem da tela (a da oficina primeiro).</summary>
    private async Task<List<PortfolioSettings>> MinhasAsync(Guid tenantId, CancellationToken ct) =>
        await _db.PortfolioSettings.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.TenantId == tenantId)
            .OrderBy(p => p.BranchId == null ? 0 : 1)
            .ThenBy(p => p.CreatedAt)
            .ToListAsync(ct);

    /// <summary>Uma vitrine da oficina de quem chamou; <c>null</c> quando é de outra (ou não existe).</summary>
    public async Task<PortfolioSettings?> PorIdAsync(Guid tenantId, Guid id, bool rastrear, CancellationToken ct)
    {
        // `TenantId` explícito mesmo com o filtro global ligado: uma guarda a mais no caminho que
        // devolve a vitrine para EDIÇÃO não custa nada.
        var consulta = _db.PortfolioSettings.IgnoreQueryFilters().Where(p => p.TenantId == tenantId && p.Id == id);
        return rastrear
            ? await consulta.FirstOrDefaultAsync(ct)
            : await consulta.AsNoTracking().FirstOrDefaultAsync(ct);
    }

    /// <summary>Nome das filiais da oficina, para a tela dizer de QUAL vitrine é cada linha.</summary>
    public async Task<Dictionary<Guid, string>> NomesDasFiliaisAsync(Guid tenantId, CancellationToken ct) =>
        await _db.Branches.IgnoreQueryFilters().AsNoTracking()
            .Where(b => b.TenantId == tenantId)
            .ToDictionaryAsync(b => b.Id, b => b.Name, ct);

    /// <summary>
    /// Salva a edição da vitrine. Campo ausente não mexe em nada — a tela manda só o que a pessoa
    /// tocou, e um "null = apagar" transformaria cada salvamento parcial numa limpeza de conteúdo.
    /// </summary>
    public async Task<ResultadoDoPortfolio> SalvarAsync(
        Guid tenantId, Guid id, EdicaoDoPortfolio p, CancellationToken ct)
    {
        var vitrine = await PorIdAsync(tenantId, id, rastrear: true, ct);
        if (vitrine is null) return ResultadoDoPortfolio.NaoEncontrado();

        var campos = new Dictionary<string, string>();
        var mudancas = new Dictionary<string, object?>();

        // ── slug ──────────────────────────────────────────────────────────────
        if (p.Slug is not null)
        {
            var slug = p.Slug.Trim().ToLowerInvariant();
            if (!SlugDoPortfolio.Valido(slug))
            {
                var sugestao = SlugDoPortfolio.Normalizar(p.Slug);
                campos["slug"] = sugestao.Length >= SlugDoPortfolio.MinimoDeCaracteres
                    ? $"Use de {SlugDoPortfolio.MinimoDeCaracteres} a {SlugDoPortfolio.MaximoDeCaracteres} caracteres, só letras minúsculas, números e hífen. Que tal \"{sugestao}\"?"
                    : $"Use de {SlugDoPortfolio.MinimoDeCaracteres} a {SlugDoPortfolio.MaximoDeCaracteres} caracteres, só letras minúsculas, números e hífen (exemplo: mare-auto-mucuripe).";
            }
            else if (!slug.Equals(vitrine.Slug, StringComparison.Ordinal))
            {
                // Único por TENANT: o mesmo endereço em outra oficina não é conflito nenhum.
                var emUso = await _db.PortfolioSettings.IgnoreQueryFilters().AsNoTracking()
                    .AnyAsync(x => x.TenantId == tenantId && x.Id != id && x.Slug == slug, ct);
                if (emUso) return ResultadoDoPortfolio.SlugEmUso();

                mudancas["slug"] = new { de = vitrine.Slug, para = slug };
                vitrine.Slug = slug;
            }
        }

        // ── destaques ─────────────────────────────────────────────────────────
        if (p.Destaques is not null)
        {
            var destaques = p.Destaques
                .Select(d => (d ?? string.Empty).Trim())
                .Where(d => d.Length > 0)
                .ToList();

            if (destaques.Count > PortfolioSettings.MaximoDeDestaques)
                campos["destaques"] =
                    $"No máximo {PortfolioSettings.MaximoDeDestaques} destaques — acima disso a página vira lista, e lista não destaca nada.";
            else if (destaques.Any(d => d.Length > MaximoDoDestaque))
                campos["destaques"] =
                    $"Cada destaque é uma frase curta, de até {MaximoDoDestaque} caracteres. Texto longo cabe em \"Sobre a oficina\".";
            else
            {
                vitrine.Highlights = [.. destaques];
                mudancas["destaques"] = destaques.Count;
            }
        }

        // ── WhatsApp ──────────────────────────────────────────────────────────
        if (p.Whatsapp is not null)
        {
            if (p.Whatsapp.Trim().Length == 0)
            {
                // Limpar é escolha legítima: a vitrine volta a cair no telefone da filial.
                vitrine.WhatsappNumber = null;
                mudancas["whatsapp"] = "limpo";
            }
            else if (Telefone.Normalizar(p.Whatsapp) is { } e164)
            {
                vitrine.WhatsappNumber = e164;
                mudancas["whatsapp"] = "alterado";
            }
            else
            {
                campos["whatsapp"] = "Telefone inválido. Escreva com DDD, como (85) 99999-0000.";
            }
        }

        // ── textos ────────────────────────────────────────────────────────────
        Aparar(p.Headline, 120, "headline", "A primeira linha tem até 120 caracteres.",
            v => vitrine.Headline = v, campos, mudancas);

        Aparar(p.Sobre, 2000, "sobre", "O texto sobre a oficina tem até 2000 caracteres.",
            v => vitrine.About = v, campos, mudancas);

        Aparar(p.Horarios, 200, "horarios", "O horário tem até 200 caracteres.",
            v => vitrine.Hours = v, campos, mudancas);

        // ── preço e listas de exclusão ────────────────────────────────────────
        if (p.MostraPrecos is { } mostra && mostra != vitrine.ShowPrices)
        {
            vitrine.ShowPrices = mostra;
            mudancas["mostraPrecos"] = mostra;
        }

        if (p.CategoriasOcultas is not null)
        {
            var categorias = p.CategoriasOcultas
                .Select(c => (c ?? string.Empty).Trim())
                .Where(c => c.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(TetoDaListaDeExclusao)
                .ToArray();
            vitrine.CategoriesHidden = categorias;
            mudancas["categoriasOcultas"] = categorias.Length;
        }

        if (p.ServicosOcultos is not null)
        {
            var servicos = p.ServicosOcultos.Distinct().Take(TetoDaListaDeExclusao).ToArray();
            vitrine.ServiceIdsHidden = servicos;
            mudancas["servicosOcultos"] = servicos.Length;
        }

        // Nada é gravado quando QUALQUER campo falhou: metade salva deixa a tela mostrando um
        // estado que ninguém pediu. Quem desfaz o que já foi escrito na entidade é o chamador, que
        // não chama o `CommitAsync`.
        if (campos.Count > 0) return ResultadoDoPortfolio.Validacao(campos);

        _log.Log(Entidade, vitrine.Id, "portfolio.salvo", mudancas);
        return ResultadoDoPortfolio.Certo(vitrine);
    }

    /// <summary>
    /// Põe a vitrine no ar (ou tira). Fica num endpoint próprio, e não num campo do <c>PUT</c>,
    /// porque é a decisão de MOSTRAR a oficina para o mundo: merece um clique só dela e uma linha
    /// própria, destacada, no histórico.
    /// </summary>
    public async Task<ResultadoDoPortfolio> PublicarAsync(
        Guid tenantId, Guid id, bool publicado, CancellationToken ct)
    {
        var vitrine = await PorIdAsync(tenantId, id, rastrear: true, ct);
        if (vitrine is null) return ResultadoDoPortfolio.NaoEncontrado();

        if (publicado && !SlugDoPortfolio.Valido(vitrine.Slug))
            return ResultadoDoPortfolio.Validacao(new Dictionary<string, string>
            {
                ["slug"] = "Escolha o endereço da página antes de publicar.",
            });

        if (vitrine.IsPublished != publicado)
        {
            vitrine.IsPublished = publicado;
            _log.Log(Entidade, vitrine.Id, publicado ? "portfolio.publicado" : "portfolio.despublicado",
                new { slug = vitrine.Slug }, highlight: true);
        }

        return ResultadoDoPortfolio.Certo(vitrine);
    }

    /// <summary>
    /// Campo de texto livre: ausente não mexe, vazio limpa, acima do limite recusa com a frase do
    /// campo. Os três textos da vitrine seguem a mesma regra, então ela mora num lugar só.
    /// </summary>
    private static void Aparar(
        string? valor, int maximo, string campo, string mensagem, Action<string?> aplicar,
        Dictionary<string, string> campos, Dictionary<string, object?> mudancas)
    {
        if (valor is null) return;

        var texto = valor.Trim();
        if (texto.Length > maximo)
        {
            campos[campo] = mensagem;
            return;
        }

        aplicar(texto.Length == 0 ? null : texto);
        mudancas[campo] = texto.Length == 0 ? "limpo" : "alterado";
    }
}
