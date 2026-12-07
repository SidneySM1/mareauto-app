using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Tecnico;

/// <summary>Campos de um link do acervo, como chegam da tela (API §26).</summary>
public sealed record EdicaoDeLink(
    string? Titulo,
    string? Url,
    TechnicalLinkKind Tipo,
    string? Marca = null,
    string? Familia = null,
    int? AnoDe = null,
    int? AnoAte = null,
    VehicleCategory? Categoria = null,
    string? Sistema = null,
    string? Observacao = null,
    /// <summary>Só a edição usa: <c>true</c> reativa um link que o DELETE tinha inativado.</summary>
    bool? Ativo = null);

/// <summary>
/// O que a consulta sabe do veículo. Tudo opcional: a gaveta abre a partir da OS (sabe tudo), da
/// ficha do veículo (sabe tudo) e da tela de gestão (às vezes não sabe nada) — e nos três casos
/// precisa devolver algo útil.
/// </summary>
public sealed record FiltroDeLinks(
    string? Marca = null,
    string? Familia = null,
    int? Ano = null,
    VehicleCategory? Categoria = null,
    string? Sistema = null,
    IReadOnlyList<TechnicalLinkKind>? Tipos = null,
    string? Busca = null,
    bool IncluirInativos = false);

/// <summary>Resultado de uma escrita: o link salvo ou o erro pronto para a borda HTTP.</summary>
public sealed class ResultadoDeLink
{
    public TechnicalLink? Link { get; init; }
    public string? Erro { get; init; }
    public string? Codigo { get; init; }
    public int Status { get; init; } = 200;
    public Dictionary<string, string> Campos { get; init; } = [];

    /// <summary>Link já existente com a MESMA url e o mesmo recorte; a tela oferece abrir em vez de duplicar.</summary>
    public TechnicalLink? Duplicado { get; init; }

    public bool Ok => Erro is null;

    public static ResultadoDeLink Feito(TechnicalLink link) => new() { Link = link };

    public static ResultadoDeLink Invalido(string mensagem, string codigo, int status = 400,
        Dictionary<string, string>? campos = null) =>
        new() { Erro = mensagem, Codigo = codigo, Status = status, Campos = campos ?? [] };
}

/// <summary>
/// O acervo de links da oficina (API §26). O que este serviço guarda é ENDEREÇO: não há upload, não
/// há proxy de PDF, não há download (APIS-EXTERNAS-VERIFICADAS §8 — o conteúdo é licenciado e a
/// cópia põe a oficina em risco de direito autoral).
///
/// Três regras moram aqui porque as três são o módulo:
/// <list type="number">
///   <item><b>Campo nulo = serve para qualquer veículo.</b> <see cref="Consulta"/> implementa isso
///   exatamente: link sem marca serve a todos; com marca e sem família serve à marca inteira;
///   <c>AnoDe</c>/<c>AnoAte</c> nulos são intervalo aberto. Sem essa regra a oficina teria de
///   cadastrar a tabela de torque de roda uma vez por carro;</item>
///   <item><b>ordem pelo uso</b> (<c>usage_count</c> desc, depois <c>created_at</c> desc): o link bom
///   sobe sem ninguém curar nada, e é a única curadoria que uma oficina de verdade mantém;</item>
///   <item><b>URL conferida no servidor</b> (<see cref="NormalizarUrl"/>): o que não é
///   <c>http</c>/<c>https</c> é <c>400 url_invalida</c>. A tela também confere, e isso não basta —
///   quem chama a API pode não ser a tela.</item>
/// </list>
///
/// O que ele NÃO faz: montar busca pronta. Isso é de <see cref="BuscasProntas"/>, que é estático e
/// não toca no banco.
/// </summary>
public interface ITechnicalLinkService
{
    /// <summary>Página do acervo que serve ao recorte, mais usados primeiro.</summary>
    Task<(IReadOnlyList<TechnicalLink> Itens, int Total)> ListarAsync(
        FiltroDeLinks filtro, int skip, int take, CancellationToken ct);

    /// <summary>Dados do veículo para a busca pronta e para o recorte do acervo; nulo se não existe.</summary>
    Task<BuscasProntas.Veiculo?> VeiculoAsync(Guid veiculoId, CancellationToken ct);

    Task<ResultadoDeLink> CriarAsync(EdicaoDeLink dados, Guid? autorId, CancellationToken ct);

    Task<ResultadoDeLink> AtualizarAsync(Guid id, EdicaoDeLink dados, CancellationToken ct);

    /// <summary>Inativa (não apaga): o link pode estar citado numa OS antiga.</summary>
    Task<ResultadoDeLink> InativarAsync(Guid id, CancellationToken ct);

    /// <summary>Conta um uso e marca a data. É o que faz o link bom subir na lista.</summary>
    Task<ResultadoDeLink> RegistrarUsoAsync(Guid id, CancellationToken ct);
}

public sealed class TechnicalLinkService : ITechnicalLinkService
{
    private readonly AppDbContext _db;
    private readonly IActivityLogger _log;
    private readonly TimeProvider _relogio;

    public TechnicalLinkService(AppDbContext db, IActivityLogger log, TimeProvider? relogio = null)
    {
        _db = db;
        _log = log;
        _relogio = relogio ?? TimeProvider.System;
    }

    public const string TipoDeEntidade = nameof(TechnicalLink);

    // ───────────────────────── Consulta ─────────────────────────

    /// <summary>
    /// A consulta do módulo, isolada para poder ser lida de uma vez — e testada contra o banco de
    /// verdade. O <c>IQueryable</c> já vem recortado no tenant pelo filtro global do
    /// <c>AppDbContext</c>.
    ///
    /// Cada cláusula aqui é a regra "campo nulo no link = serve para qualquer veículo" escrita em
    /// SQL. Repare que o lado NULO é sempre o do LINK: quando a CONSULTA não sabe o ano, ela não
    /// filtra ano nenhum — não saber o ano do carro não é motivo para esconder o diagrama que diz
    /// "2016 a 2020". Já quando a consulta sabe, o link com faixa só entra se o ano couber nela.
    /// </summary>
    public static IQueryable<TechnicalLink> Consulta(IQueryable<TechnicalLink> fonte, FiltroDeLinks filtro)
    {
        if (!filtro.IncluirInativos)
            fonte = fonte.Where(l => l.IsActive);

        var marca = Chave(filtro.Marca);
        if (marca is not null)
            fonte = fonte.Where(l => l.Brand == null || l.Brand.ToLower() == marca);

        var familia = Chave(filtro.Familia);
        if (familia is not null)
            fonte = fonte.Where(l => l.ModelFamily == null || l.ModelFamily.ToLower() == familia);

        if (filtro.Ano is { } ano)
            fonte = fonte.Where(l => (l.YearFrom == null || ano >= l.YearFrom) && (l.YearTo == null || ano <= l.YearTo));

        if (filtro.Categoria is { } categoria)
            fonte = fonte.Where(l => l.Category == null || l.Category == categoria);

        var sistema = Chave(filtro.Sistema);
        if (sistema is not null)
            fonte = fonte.Where(l => l.System == null || l.System == sistema);

        if (filtro.Tipos is { Count: > 0 })
        {
            // Materializado numa List: é o que o provedor traduz com segurança para `IN (...)`.
            var tipos = filtro.Tipos.ToList();
            fonte = fonte.Where(l => tipos.Contains(l.Kind));
        }

        if (Chave(filtro.Busca) is { } busca)
        {
            // ToLower dos dois lados: LIKE é sensível a maiúsculas no PostgreSQL (não no SQLite), e
            // quem busca "diagrama" não quer saber como o título foi digitado.
            fonte = fonte.Where(l =>
                l.Title.ToLower().Contains(busca)
                || (l.Notes != null && l.Notes.ToLower().Contains(busca))
                || (l.ModelFamily != null && l.ModelFamily.ToLower().Contains(busca))
                || (l.Brand != null && l.Brand.ToLower().Contains(busca))
                || l.Url.ToLower().Contains(busca));
        }

        // A ordem do módulo: mais USADO primeiro, empate pelo mais recente. Id no fim para a página
        // 2 não repetir linha quando dez links têm uso zero e o mesmo instante de criação (o seed
        // grava tudo no mesmo segundo).
        return fonte
            .OrderByDescending(l => l.UsageCount)
            .ThenByDescending(l => l.CreatedAt)
            .ThenByDescending(l => l.Id);
    }

    public async Task<(IReadOnlyList<TechnicalLink> Itens, int Total)> ListarAsync(
        FiltroDeLinks filtro, int skip, int take, CancellationToken ct)
    {
        var consulta = Consulta(_db.TechnicalLinks.AsNoTracking(), filtro);
        var total = await consulta.CountAsync(ct);
        var itens = await consulta.Skip(skip).Take(take).ToListAsync(ct);
        return (itens, total);
    }

    public async Task<BuscasProntas.Veiculo?> VeiculoAsync(Guid veiculoId, CancellationToken ct)
    {
        // Leitura de `vehicles` (módulo veiculos): só isto, e sem FK — o acervo não pertence a um
        // veículo, ele só usa marca/família/ano/categoria para montar busca e recortar a lista.
        var v = await _db.Vehicles.AsNoTracking()
            .Where(x => x.Id == veiculoId)
            .Select(x => new { x.Brand, x.ModelFamily, x.Model, x.ModelYear, x.ManufactureYear, x.Category })
            .FirstOrDefaultAsync(ct);

        if (v is null) return null;

        return new BuscasProntas.Veiculo(
            string.IsNullOrWhiteSpace(v.Brand) ? null : v.Brand,
            string.IsNullOrWhiteSpace(v.ModelFamily) ? null : v.ModelFamily,
            string.IsNullOrWhiteSpace(v.Model) ? null : v.Model,
            v.ModelYear ?? v.ManufactureYear,
            v.Category);
    }

    // ───────────────────────── Escrita ─────────────────────────

    public async Task<ResultadoDeLink> CriarAsync(EdicaoDeLink dados, Guid? autorId, CancellationToken ct)
    {
        if (Validar(dados, out var campos, out var url) is { } erro) return erro;

        var link = new TechnicalLink
        {
            Title = dados.Titulo!.Trim(),
            Url = url!,
            Kind = dados.Tipo,
            CreatedByUserId = autorId,
            IsActive = true,
        };
        Aplicar(link, dados);

        var duplicado = await DuplicadoAsync(link, null, ct);
        if (duplicado is not null)
            return new ResultadoDeLink
            {
                Erro = $"Este link já está no acervo como \"{duplicado.Title}\". Abra o que existe ou mude o recorte (marca, família, ano ou sistema).",
                Codigo = CodigoLinkDuplicado,
                Status = StatusCodes409,
                Duplicado = duplicado,
            };

        _db.TechnicalLinks.Add(link);
        _log.Log(TipoDeEntidade, link.Id, "criou", new { link.Title, link.Url, tipo = link.Kind.ToString(), alcance = link.Alcance() });

        return ResultadoDeLink.Feito(link);
    }

    public async Task<ResultadoDeLink> AtualizarAsync(Guid id, EdicaoDeLink dados, CancellationToken ct)
    {
        var link = await _db.TechnicalLinks.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (link is null) return NaoEncontrado();

        if (Validar(dados, out var campos, out var url) is { } erro) return erro;

        var antes = new { link.Title, link.Url, Tipo = link.Kind.ToString(), Alcance = link.Alcance(), link.IsActive };

        link.Title = dados.Titulo!.Trim();
        link.Url = url!;
        link.Kind = dados.Tipo;
        if (dados.Ativo is { } ativo) link.IsActive = ativo;
        Aplicar(link, dados);

        var duplicado = await DuplicadoAsync(link, link.Id, ct);
        if (duplicado is not null)
            return new ResultadoDeLink
            {
                Erro = $"Já existe \"{duplicado.Title}\" com este endereço e o mesmo recorte.",
                Codigo = CodigoLinkDuplicado,
                Status = StatusCodes409,
                Duplicado = duplicado,
            };

        _log.Log(TipoDeEntidade, link.Id, "editou", new
        {
            de = antes,
            para = new { link.Title, link.Url, Tipo = link.Kind.ToString(), Alcance = link.Alcance(), link.IsActive },
        });

        return ResultadoDeLink.Feito(link);
    }

    public async Task<ResultadoDeLink> InativarAsync(Guid id, CancellationToken ct)
    {
        var link = await _db.TechnicalLinks.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (link is null) return NaoEncontrado();

        // Inativa em vez de apagar: o link pode estar citado numa OS antiga, e um histórico que
        // perde a referência do que foi consultado vale menos que uma linha morta na tabela.
        if (link.IsActive)
        {
            link.IsActive = false;
            _log.Log(TipoDeEntidade, link.Id, "removeu", new { link.Title, link.Url });
        }

        return ResultadoDeLink.Feito(link);
    }

    public async Task<ResultadoDeLink> RegistrarUsoAsync(Guid id, CancellationToken ct)
    {
        var link = await _db.TechnicalLinks.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (link is null) return NaoEncontrado();

        // Link inativo continua contando uso se alguém chegou nele por um caminho antigo: a conta é
        // do histórico, e recusar aqui só produziria um erro que ninguém sabe resolver na baia.
        link.UsageCount += 1;
        link.LastUsedAt = _relogio.GetUtcNow().UtcDateTime;

        // Registra o uso (API §0: todo POST grava). Vale mais do que parece: "quem abriu o diagrama
        // antes de desmontar" é exatamente o que se quer saber quando o serviço volta.
        _log.Log(TipoDeEntidade, link.Id, "usou", new { link.Title, usos = link.UsageCount });

        return ResultadoDeLink.Feito(link);
    }

    // ───────────────────────── Validação ─────────────────────────

    public const string CodigoUrlInvalida = "url_invalida";
    public const string CodigoLinkDuplicado = "operacao_invalida";
    private const int StatusCodes409 = 409;

    /// <summary>
    /// Confere a URL e devolve a forma gravada, ou <c>null</c> se não serve. Aceita só
    /// <c>http</c>/<c>https</c> — e é por isso que a conferência está no SERVIDOR: um
    /// <c>javascript:alert(1)</c> gravado aqui sairia como link clicável na tela de outra pessoa, e
    /// um <c>file:///C:/...</c> seria um link que só funciona no computador de quem salvou.
    ///
    /// Sem esquema nenhum ("duckduckgo.com/?q=…") a pessoa quis dizer <c>https</c>: completar é o
    /// certo. Recusar o que é claramente um endereço, porque faltou o prefixo que o navegador esconde
    /// há dez anos, é recusar por burocracia.
    /// </summary>
    public static string? NormalizarUrl(string? bruta)
    {
        var texto = bruta?.Trim();
        if (string.IsNullOrEmpty(texto)) return null;

        // Espaço no meio não é URL: é um texto que alguém colou junto ("veja aqui https://…").
        if (texto.Any(char.IsWhiteSpace)) return null;

        if (!texto.Contains("://", StringComparison.Ordinal))
        {
            // Só completa o que PARECE domínio. "javascript:alert(1)" tem ':' e não '://', e cair
            // aqui viraria "https://javascript:alert(1)" — recusar é o certo.
            if (texto.Contains(':', StringComparison.Ordinal) || !texto.Contains('.', StringComparison.Ordinal))
                return null;
            texto = "https://" + texto;
        }

        if (!Uri.TryCreate(texto, UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return null;
        if (string.IsNullOrWhiteSpace(uri.Host)) return null;
        if (texto.Length > TechnicalLink.TamanhoMaximoDaUrl) return null;

        return texto;
    }

    /// <summary>Recorta e normaliza o sistema: minúsculas, para a comparação não depender de quem digitou.</summary>
    public static string? NormalizarSistema(string? bruto)
    {
        var texto = bruto?.Trim();
        if (string.IsNullOrEmpty(texto)) return null;
        return texto.Length > TechnicalLink.TamanhoMaximoDoSistema
            ? texto[..TechnicalLink.TamanhoMaximoDoSistema].ToLowerInvariant()
            : texto.ToLowerInvariant();
    }

    private static ResultadoDeLink? Validar(EdicaoDeLink dados, out Dictionary<string, string> campos, out string? url)
    {
        campos = [];
        url = NormalizarUrl(dados.Url);

        if (string.IsNullOrWhiteSpace(dados.Titulo))
            campos["titulo"] = "Dê um nome que você vá reconhecer depois. Ex.: \"Diagrama elétrico CG 160 Fan\".";
        else if (dados.Titulo.Trim().Length > TechnicalLink.TamanhoMaximoDoTitulo)
            campos["titulo"] = $"Use até {TechnicalLink.TamanhoMaximoDoTitulo} caracteres no título.";

        if (dados.Observacao is { } obs && obs.Trim().Length > TechnicalLink.TamanhoMaximoDaObservacao)
            campos["observacao"] = $"Use até {TechnicalLink.TamanhoMaximoDaObservacao} caracteres na observação.";

        // Família sem marca não recorta nada de útil: "Gol" existe na Volkswagen, e um link marcado
        // só com a família apareceria para carro de qualquer marca com esse nome de modelo.
        if (!string.IsNullOrWhiteSpace(dados.Familia) && string.IsNullOrWhiteSpace(dados.Marca))
            campos["marca"] = "Informe a marca junto com a família, ou deixe as duas em branco para o link servir a qualquer veículo.";

        foreach (var (campo, ano) in new[] { ("anoDe", dados.AnoDe), ("anoAte", dados.AnoAte) })
        {
            if (ano is { } valor && (valor < TechnicalLink.AnoMinimo || valor > TechnicalLink.AnoMaximo))
                campos[campo] = $"Ano entre {TechnicalLink.AnoMinimo} e {TechnicalLink.AnoMaximo}, ou em branco.";
        }

        if (dados.AnoDe is { } de && dados.AnoAte is { } ate && de > ate)
            campos["anoAte"] = "O ano final não pode ser antes do inicial.";

        // A URL por último e com código PRÓPRIO: API §24 define `url_invalida` para este caso, e a
        // tela trata esse code de um jeito (destaca o campo e explica o http) diferente de `validacao`.
        if (url is null)
        {
            if (campos.Count > 0)
            {
                campos["url"] = "Cole o endereço começando com http:// ou https://.";
                return ResultadoDeLink.Invalido("Confira os campos destacados.", "validacao", 400, campos);
            }

            return ResultadoDeLink.Invalido(
                "Esse endereço não serve. Cole o link completo da página, começando com http:// ou https://.",
                CodigoUrlInvalida, 400, new Dictionary<string, string> { ["url"] = "Endereço inválido." });
        }

        return campos.Count > 0
            ? ResultadoDeLink.Invalido("Confira os campos destacados.", "validacao", 400, campos)
            : null;
    }

    private static void Aplicar(TechnicalLink link, EdicaoDeLink dados)
    {
        link.Brand = Texto(dados.Marca, TechnicalLink.TamanhoMaximoDaMarca);
        link.ModelFamily = Texto(dados.Familia, TechnicalLink.TamanhoMaximoDaFamilia);
        link.YearFrom = dados.AnoDe;
        link.YearTo = dados.AnoAte;
        link.Category = dados.Categoria;
        link.System = NormalizarSistema(dados.Sistema);
        link.Notes = Texto(dados.Observacao, TechnicalLink.TamanhoMaximoDaObservacao);

        // Marca sem família é recorte legítimo (serve à marca inteira); família sem marca não é, e a
        // validação já barrou — aqui fica a garantia de que nada escapa por outro caminho.
        if (link.Brand is null) link.ModelFamily = null;
    }

    /// <summary>
    /// Mesma URL E mesmo recorte = a pessoa está salvando duas vezes o que já tem. Mesma URL com
    /// recorte DIFERENTE é caso legítimo ("vale para o 1.0 8v" e "vale para o 1.6"), e por isso não
    /// há índice único em <c>(tenant_id, url)</c> — seria um 500 na cara de quem está salvando.
    /// </summary>
    private async Task<TechnicalLink?> DuplicadoAsync(TechnicalLink candidato, Guid? ignorar, CancellationToken ct)
    {
        var url = candidato.Url.ToLowerInvariant();
        return await _db.TechnicalLinks.AsNoTracking()
            .Where(l => l.Id != ignorar
                && l.IsActive
                && l.Url.ToLower() == url
                && l.Brand == candidato.Brand
                && l.ModelFamily == candidato.ModelFamily
                && l.YearFrom == candidato.YearFrom
                && l.YearTo == candidato.YearTo
                && l.Category == candidato.Category
                && l.System == candidato.System)
            .FirstOrDefaultAsync(ct);
    }

    private static ResultadoDeLink NaoEncontrado() =>
        ResultadoDeLink.Invalido("Este link não está mais no acervo.", "nao_encontrado", 404);

    private static string? Texto(string? bruto, int maximo)
    {
        var texto = bruto?.Trim();
        if (string.IsNullOrEmpty(texto)) return null;
        return texto.Length > maximo ? texto[..maximo] : texto;
    }

    /// <summary>Chave de comparação: recortada e em minúsculas, ou nulo quando não há nada a comparar.</summary>
    private static string? Chave(string? bruto)
    {
        var texto = bruto?.Trim();
        return string.IsNullOrEmpty(texto) ? null : texto.ToLowerInvariant();
    }
}
