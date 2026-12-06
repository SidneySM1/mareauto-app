using System.Globalization;
using System.Text;
using System.Text.Json;
using MareAuto.API.Common;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Services.Common;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Auditoria;

/// <summary>
/// O miolo do módulo <c>auditoria</c>: ler filtros, recortar a consulta, transformar o
/// <c>changesJson</c> num diff legível e montar o CSV. Fica separado dos endpoints para os testes
/// exercitarem a consulta direto no <c>AppDbContext</c> (SQLite), sem subir HTTP.
///
/// Tudo aqui é SOMENTE LEITURA sobre o <c>ActivityLog</c> que a fundação grava (PLANO §3.20): o módulo
/// não cria entidade, não escreve log e não conhece as entidades dos outros módulos — por isso o
/// tratamento do <c>changesJson</c> é tolerante a formato (ver <see cref="Diff"/>).
/// </summary>
public static class AuditoriaConsulta
{
    /// <summary>Teto de linhas da exportação: o CSV é uma ferramenta de conferência, não um dump do banco.</summary>
    public const int MaxLinhasCsv = 20_000;

    /// <summary>
    /// Filtros de API §21. <c>De</c>/<c>Ate</c> já em UTC (datas sem hora são resolvidas no fuso do
    /// tenant antes de chegar aqui); <c>Ate</c> é exclusivo (fim do dia + 1 tick).
    /// </summary>
    public sealed record Filtro(
        string? Entidade = null,
        Guid? EntidadeId = null,
        string? Acao = null,
        Guid? AtorId = null,
        DateTime? De = null,
        DateTime? Ate = null,
        bool? Destaque = null,
        string? Busca = null);

    // ───────────────────────── Leitura dos filtros ─────────────────────────

    /// <summary>
    /// Lê a query string. Datas sem hora valem o dia inteiro no fuso do tenant (quem audita pensa em
    /// "ontem", não em "ontem 03:00Z"); datas com hora vão como vieram.
    /// </summary>
    public static Filtro LerFiltro(HttpRequest req, string? timezone)
    {
        var q = req.Query;
        return new Filtro(
            Entidade: Texto(q["entidade"]),
            EntidadeId: Guid.TryParse(q["entidadeId"], out var entidadeId) ? entidadeId : null,
            Acao: Texto(q["acao"]),
            AtorId: Guid.TryParse(q["atorId"], out var atorId) ? atorId : null,
            De: LerInstante(Texto(q["de"]), timezone, fimDoDia: false),
            Ate: LerInstante(Texto(q["ate"]), timezone, fimDoDia: true),
            Destaque: bool.TryParse(q["destaque"], out var destaque) ? destaque : null,
            Busca: Texto(q["q"]));
    }

    private static string? Texto(Microsoft.Extensions.Primitives.StringValues valores)
    {
        var v = valores.FirstOrDefault()?.Trim();
        return string.IsNullOrEmpty(v) ? null : v;
    }

    /// <summary><c>2026-12-06</c> → 00:00 (ou 23:59:59.999 com <paramref name="fimDoDia"/>) no fuso do tenant, em UTC.</summary>
    public static DateTime? LerInstante(string? valor, string? timezone, bool fimDoDia)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;

        if (DateOnly.TryParseExact(valor, "yyyy-MM-dd", out var dia))
        {
            var local = fimDoDia
                ? dia.ToDateTime(new TimeOnly(23, 59, 59, 999))
                : dia.ToDateTime(TimeOnly.MinValue);
            return FusoHorario.ParaUtc(local, timezone);
        }

        return DateTime.TryParse(valor, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var instante)
            ? instante
            : null;
    }

    // ───────────────────────── Consulta ─────────────────────────

    /// <summary>
    /// Aplica os filtros. O recorte por tenant NÃO é feito aqui de propósito: ele vem do filtro global
    /// do <c>AppDbContext</c> (CONTEXTO §4.2), que vale para toda consulta — e é isso que o teste de
    /// isolamento verifica. Nenhuma rota deste módulo usa <c>IgnoreQueryFilters</c>.
    /// </summary>
    public static IQueryable<ActivityLog> Filtrar(IQueryable<ActivityLog> origem, Filtro f)
    {
        var query = origem;

        if (f.De is { } de) query = query.Where(e => e.At >= de);
        if (f.Ate is { } ate) query = query.Where(e => e.At <= ate);
        if (f.EntidadeId is { } entidadeId) query = query.Where(e => e.EntityId == entidadeId);
        if (f.AtorId is { } atorId) query = query.Where(e => e.ActorId == atorId);
        if (f.Destaque is { } destaque) query = query.Where(e => e.Highlight == destaque);

        // "service_order" e "ServiceOrder" são a mesma coisa para quem filtra: aceita as duas grafias.
        if (!string.IsNullOrWhiteSpace(f.Entidade))
        {
            var variantes = VariantesDeEntidade(f.Entidade);
            query = query.Where(e => variantes.Contains(e.EntityType.ToLower()));
        }

        // Ação sem ponto é tratada como verbo e casa com qualquer entidade ("created" → "quote.created").
        if (!string.IsNullOrWhiteSpace(f.Acao))
        {
            var acao = f.Acao.Trim().ToLowerInvariant();
            if (acao.Contains('.'))
                query = query.Where(e => e.Action.ToLower() == acao);
            else
            {
                var sufixo = "." + acao;
                query = query.Where(e => e.Action.ToLower() == acao || e.Action.ToLower().EndsWith(sufixo));
            }
        }

        // Busca livre: ator, ação, tipo de entidade e o próprio diff (achar "Aprovado" ou uma placa).
        if (!string.IsNullOrWhiteSpace(f.Busca))
        {
            var termo = f.Busca.Trim().ToLowerInvariant();
            query = query.Where(e =>
                e.ActorName.ToLower().Contains(termo) ||
                e.Action.ToLower().Contains(termo) ||
                e.EntityType.ToLower().Contains(termo) ||
                (e.ChangesJson != null && e.ChangesJson.ToLower().Contains(termo)));
        }

        return query;
    }

    /// <summary>Grafias aceitas para um tipo de entidade, em minúsculas (com e sem separadores).</summary>
    public static string[] VariantesDeEntidade(string entidade)
    {
        var bruta = entidade.Trim().ToLowerInvariant();
        var compacta = Rotulos.NormalizarChave(entidade);
        return bruta == compacta ? [bruta] : [bruta, compacta];
    }

    /// <summary>Ordenação (API §0). Padrão: mais recente primeiro — é como se lê auditoria.</summary>
    public static IQueryable<ActivityLog> Ordenar(IQueryable<ActivityLog> query, ParametrosDePagina p)
    {
        var campo = p.CampoOrdenacao?.ToLowerInvariant();
        var desc = p.Descendente || campo is null;

        return campo switch
        {
            "entidade" => desc ? query.OrderByDescending(e => e.EntityType).ThenByDescending(e => e.At) : query.OrderBy(e => e.EntityType).ThenByDescending(e => e.At),
            "acao" => desc ? query.OrderByDescending(e => e.Action).ThenByDescending(e => e.At) : query.OrderBy(e => e.Action).ThenByDescending(e => e.At),
            "ator" => desc ? query.OrderByDescending(e => e.ActorName).ThenByDescending(e => e.At) : query.OrderBy(e => e.ActorName).ThenByDescending(e => e.At),
            "destaque" => desc ? query.OrderByDescending(e => e.Highlight).ThenByDescending(e => e.At) : query.OrderBy(e => e.Highlight).ThenByDescending(e => e.At),
            _ => desc ? query.OrderByDescending(e => e.At).ThenByDescending(e => e.Id) : query.OrderBy(e => e.At).ThenBy(e => e.Id),
        };
    }

    /// <summary>Página pronta: filtra, ordena, pagina e projeta. Usada pelo endpoint e pelos testes.</summary>
    public static async Task<Page<AuditoriaItem>> PaginarAsync(IQueryable<ActivityLog> origem, Filtro f, ParametrosDePagina p, CancellationToken ct = default)
    {
        var query = Filtrar(origem, f);
        var total = await query.CountAsync(ct);
        if (total == 0) return Page<AuditoriaItem>.Vazia(p);

        var linhas = await Ordenar(query, p).Aplicar(p).ToListAsync(ct);
        return Paginacao.Montar(linhas.Select(ParaItem).ToList(), total, p);
    }

    // ───────────────────────── Projeção ─────────────────────────

    public static AuditoriaItem ParaItem(ActivityLog log)
    {
        var alteracoes = Diff(log.ChangesJson);
        return new AuditoriaItem(
            log.Id,
            log.At,
            log.EntityType,
            log.EntityId,
            Rotulos.Entidade(log.EntityType),
            log.Action,
            Rotulos.Acao(log.Action),
            ParaAtor(log),
            log.Highlight,
            Resumo(alteracoes),
            alteracoes.Count);
    }

    public static AuditoriaDetalhe ParaDetalhe(ActivityLog log)
    {
        var alteracoes = Diff(log.ChangesJson);
        return new AuditoriaDetalhe(
            log.Id,
            log.At,
            log.EntityType,
            log.EntityId,
            Rotulos.Entidade(log.EntityType),
            log.Action,
            Rotulos.Acao(log.Action),
            ParaAtor(log),
            log.Highlight,
            Resumo(alteracoes),
            log.Ip,
            alteracoes,
            log.ChangesJson);
    }

    public static AtorResumo ParaAtor(ActivityLog log)
    {
        var nome = string.IsNullOrWhiteSpace(log.ActorName) ? ActivityLogger.AtorSistema : log.ActorName;
        return new AtorResumo(log.ActorId, nome, Iniciais(nome));
    }

    /// <summary>"Ana Maria Souza" → "AS"; "Sistema" → "S". Nunca mais de duas letras.</summary>
    public static string Iniciais(string nome)
    {
        var partes = nome.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (partes.Length == 0) return "?";
        var primeira = char.ToUpperInvariant(partes[0][0]);
        if (partes.Length == 1) return primeira.ToString();
        return $"{primeira}{char.ToUpperInvariant(partes[^1][0])}";
    }

    /// <summary>
    /// Frase curta para a linha da tabela: até duas alterações formatadas em pt-BR
    /// ("Status: Aprovado → Em execução"). Vazio quando o log não traz diff.
    /// </summary>
    public static string Resumo(IReadOnlyList<AuditoriaAlteracao> alteracoes)
    {
        if (alteracoes.Count == 0) return string.Empty;

        var partes = alteracoes.Take(2).Select(a =>
        {
            var para = FormatarPt(a.Para, a.Tipo);
            if (!a.Era) return $"{a.Rotulo}: {para}";
            return $"{a.Rotulo}: {FormatarPt(a.De, a.Tipo)} → {para}";
        });

        var texto = string.Join(" · ", partes);
        return alteracoes.Count > 2 ? $"{texto} · +{alteracoes.Count - 2}" : texto;
    }

    /// <summary>Valor em pt-BR para texto corrido (resumo e CSV). A tela formata por conta dela (labels/auditoria.ts).</summary>
    public static string FormatarPt(string? valor, string tipo)
    {
        if (string.IsNullOrEmpty(valor)) return "vazio";

        switch (tipo)
        {
            case AuditoriaAlteracao.Tipos.Booleano:
                return valor is "true" ? "Sim" : "Não";

            case AuditoriaAlteracao.Tipos.Dinheiro:
                return decimal.TryParse(valor, NumberStyles.Any, CultureInfo.InvariantCulture, out var dinheiro)
                    ? dinheiro.ToString("C2", CulturaBr)
                    : valor;

            case AuditoriaAlteracao.Tipos.Numero:
                return decimal.TryParse(valor, NumberStyles.Any, CultureInfo.InvariantCulture, out var numero)
                    ? numero.ToString("0.##", CulturaBr)
                    : valor;

            case AuditoriaAlteracao.Tipos.Data:
                if (DateTime.TryParse(valor, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var data))
                    return data.TimeOfDay == TimeSpan.Zero ? data.ToString("dd/MM/yyyy", CulturaBr) : data.ToString("dd/MM/yyyy HH:mm", CulturaBr);
                return valor;

            default:
                return valor;
        }
    }

    private static readonly CultureInfo CulturaBr = CultureInfo.GetCultureInfo("pt-BR");

    // ───────────────────────── Diff do changesJson ─────────────────────────

    /// <summary>
    /// Campos que nunca devem aparecer na tela, mesmo que algum módulo erre e os grave. O contrato do
    /// <c>IActivityLogger</c> já proíbe segredo no <c>changesJson</c>; isto é a segunda tranca, porque a
    /// auditoria é lida por Dono/Gerente e um vazamento aqui seria permanente (tabela append-only).
    /// </summary>
    private static readonly string[] PedacosProibidos =
        ["senha", "password", "token", "secret", "apikey", "chaveapi", "authorization", "credential", "privatekey"];

    /// <summary>Palavras que tornam um número dinheiro (R$) em vez de contagem.</summary>
    private static readonly string[] PedacosDeDinheiro =
        ["valor", "total", "preco", "price", "amount", "custo", "cost", "desconto", "discount", "subtotal", "pago", "paid", "comissao", "commission", "sinal"];

    /// <summary>Nomes de propriedade que formam um par antes/depois.</summary>
    private static readonly string[] ChavesDeAntes = ["de", "antes", "from", "old", "anterior", "before"];
    private static readonly string[] ChavesDeDepois = ["para", "depois", "to", "new", "novo", "after"];

    /// <summary>
    /// Converte o <c>changesJson</c> em linhas de diff. Tolera os três formatos que aparecem na prática,
    /// porque cada módulo escreve o seu log e nenhum esquema é imposto pela fundação:
    /// <list type="bullet">
    /// <item><c>{"antes":{…},"depois":{…}}</c> — par de objetos (também <c>before/after</c>, <c>old/new</c>);</item>
    /// <item><c>{"status":{"de":"Approved","para":"InProgress"}}</c> — par por campo;</item>
    /// <item><c>{"ip":"1.2.3.4","slug":"demo"}</c> — valores simples (log de criação/ação, sem "antes").</item>
    /// </list>
    /// JSON inválido não quebra a tela: devolve uma linha única com o texto cru.
    /// </summary>
    public static IReadOnlyList<AuditoriaAlteracao> Diff(string? changesJson)
    {
        if (string.IsNullOrWhiteSpace(changesJson)) return [];

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(changesJson);
        }
        catch (JsonException)
        {
            return [Linha("valor", null, changesJson.Trim(), AuditoriaAlteracao.Tipos.Texto, era: false)];
        }

        using (doc)
        {
            var raiz = doc.RootElement;
            if (raiz.ValueKind != JsonValueKind.Object)
                return [Linha("valor", null, TextoDe(raiz), TipoDe("valor", raiz), era: false)];

            if (TentarParDeObjetos(raiz, out var antes, out var depois))
                return DiffDeObjetos(antes, depois);

            var linhas = new List<AuditoriaAlteracao>();
            foreach (var prop in raiz.EnumerateObject())
            {
                if (Proibido(prop.Name)) continue;

                if (TentarParDeCampo(prop.Value, out var de, out var para))
                    linhas.Add(Linha(prop.Name, TextoDe(de), TextoDe(para), TipoDe(prop.Name, Referencia(de, para)), era: true));
                else
                    linhas.Add(Linha(prop.Name, null, TextoDe(prop.Value), TipoDe(prop.Name, prop.Value), era: false));
            }
            return linhas;
        }
    }

    private static AuditoriaAlteracao Linha(string campo, string? de, string? para, string tipo, bool era) =>
        new(campo, Rotulos.CampoAuditoria(campo), de, para, tipo, era);

    /// <summary>Formato <c>{"antes":{…},"depois":{…}}</c>: os dois lados precisam ser objetos.</summary>
    private static bool TentarParDeObjetos(JsonElement raiz, out JsonElement antes, out JsonElement depois)
    {
        antes = default;
        depois = default;

        foreach (var chave in ChavesDeAntes)
            if (raiz.TryGetProperty(chave, out var lado) && lado.ValueKind == JsonValueKind.Object) { antes = lado; break; }

        foreach (var chave in ChavesDeDepois)
            if (raiz.TryGetProperty(chave, out var lado) && lado.ValueKind == JsonValueKind.Object) { depois = lado; break; }

        return antes.ValueKind == JsonValueKind.Object && depois.ValueKind == JsonValueKind.Object;
    }

    /// <summary>União das chaves (ordem do "depois" primeiro), uma linha por campo que mudou.</summary>
    private static List<AuditoriaAlteracao> DiffDeObjetos(JsonElement antes, JsonElement depois)
    {
        var linhas = new List<AuditoriaAlteracao>();
        var vistos = new HashSet<string>(StringComparer.Ordinal);

        foreach (var prop in depois.EnumerateObject())
        {
            vistos.Add(prop.Name);
            if (Proibido(prop.Name)) continue;
            var anterior = antes.TryGetProperty(prop.Name, out var valorAntes) ? valorAntes : default;
            var textoAntes = anterior.ValueKind == JsonValueKind.Undefined ? null : TextoDe(anterior);
            var textoDepois = TextoDe(prop.Value);
            if (textoAntes == textoDepois) continue;   // ruído: campo enviado mas sem mudança
            linhas.Add(Linha(prop.Name, textoAntes, textoDepois, TipoDe(prop.Name, Referencia(anterior, prop.Value)), era: true));
        }

        // Campo que existia antes e desapareceu (foi limpo) também é uma alteração.
        foreach (var prop in antes.EnumerateObject())
        {
            if (vistos.Contains(prop.Name) || Proibido(prop.Name)) continue;
            linhas.Add(Linha(prop.Name, TextoDe(prop.Value), null, TipoDe(prop.Name, prop.Value), era: true));
        }

        return linhas;
    }

    /// <summary>Formato <c>{"de":…,"para":…}</c> num campo. Aceita um lado só (campo que nasceu ou foi limpo).</summary>
    private static bool TentarParDeCampo(JsonElement valor, out JsonElement de, out JsonElement para)
    {
        de = default;
        para = default;
        if (valor.ValueKind != JsonValueKind.Object) return false;

        var propriedades = valor.EnumerateObject().ToList();
        if (propriedades.Count is 0 or > 2) return false;

        var temDe = false;
        var temPara = false;
        foreach (var p in propriedades)
        {
            if (ChavesDeAntes.Contains(p.Name, StringComparer.OrdinalIgnoreCase)) { de = p.Value; temDe = true; }
            else if (ChavesDeDepois.Contains(p.Name, StringComparer.OrdinalIgnoreCase)) { para = p.Value; temPara = true; }
            else return false;   // objeto comum, não é par antes/depois
        }
        return temDe || temPara;
    }

    /// <summary>Lado que define o tipo do campo: o "depois", ou o "antes" quando o valor novo é nulo/ausente.</summary>
    private static JsonElement Referencia(JsonElement de, JsonElement para) =>
        para.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? de : para;

    private static bool Proibido(string campo)
    {
        var chave = Rotulos.NormalizarChave(campo);
        return PedacosProibidos.Any(p => chave.Contains(p, StringComparison.Ordinal));
    }

    /// <summary>Valor como texto, sem formatar (a tela formata). <c>null</c> para ausente/nulo.</summary>
    private static string? TextoDe(JsonElement valor) => valor.ValueKind switch
    {
        JsonValueKind.Undefined or JsonValueKind.Null => null,
        JsonValueKind.String => valor.GetString(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Number => valor.GetRawText(),
        _ => valor.GetRawText(),
    };

    private static string TipoDe(string campo, JsonElement valor)
    {
        switch (valor.ValueKind)
        {
            case JsonValueKind.True or JsonValueKind.False:
                return AuditoriaAlteracao.Tipos.Booleano;

            case JsonValueKind.Number:
                var chave = Rotulos.NormalizarChave(campo);
                return PedacosDeDinheiro.Any(p => chave.Contains(p, StringComparison.Ordinal))
                    ? AuditoriaAlteracao.Tipos.Dinheiro
                    : AuditoriaAlteracao.Tipos.Numero;

            case JsonValueKind.String:
                var texto = valor.GetString();
                return !string.IsNullOrEmpty(texto) && EhDataIso(texto)
                    ? AuditoriaAlteracao.Tipos.Data
                    : AuditoriaAlteracao.Tipos.Texto;

            case JsonValueKind.Object or JsonValueKind.Array:
                return AuditoriaAlteracao.Tipos.Json;

            default:
                return AuditoriaAlteracao.Tipos.Texto;
        }
    }

    /// <summary><c>2026-12-06</c> ou <c>2026-12-06T14:03:00Z</c> — o que a API grava (API §0).</summary>
    public static bool EhDataIso(string texto) =>
        texto.Length >= 10 && texto.Length <= 33
        && texto[4] == '-' && texto[7] == '-'
        && (texto.Length == 10 || texto[10] is 'T' or ' ')
        && DateTime.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _);

    // ───────────────────────── CSV ─────────────────────────

    /// <summary>Cabeçalho do CSV exportado (em pt-BR, na ordem das colunas).</summary>
    public static readonly string[] ColunasCsv =
        ["Data/hora", "Entidade", "Identificador", "Ação", "Autor", "Destaque", "Alterações", "IP"];

    /// <summary>Separador <c>;</c>: é o que o Excel em pt-BR espera (com <c>,</c> ele joga tudo numa coluna).</summary>
    public const char SeparadorCsv = ';';

    /// <summary>
    /// CSV dos registros já filtrados, com BOM UTF-8 (sem ele o Excel estraga os acentos). Data/hora no
    /// fuso do tenant, porque quem confere compara com o horário da oficina.
    /// </summary>
    public static string MontarCsv(IEnumerable<ActivityLog> logs, string? timezone)
    {
        var sb = new StringBuilder();
        sb.Append('﻿');
        sb.AppendLine(string.Join(SeparadorCsv, ColunasCsv));

        foreach (var log in logs)
        {
            var item = ParaItem(log);
            var local = FusoHorario.ParaLocal(log.At, timezone);
            sb.AppendLine(string.Join(SeparadorCsv, [
                Campo(local.ToString("dd/MM/yyyy HH:mm:ss", CulturaBr)),
                Campo(item.EntidadeRotulo),
                Campo(log.EntityId.ToString()),
                Campo(item.AcaoRotulo),
                Campo(item.Ator.Nome),
                Campo(log.Highlight ? "Sim" : "Não"),
                Campo(item.Resumo),
                Campo(log.Ip ?? string.Empty),
            ]));
        }

        return sb.ToString();
    }

    /// <summary>Escapa um campo: aspas duplicadas e cercas quando há separador, aspas ou quebra de linha.</summary>
    public static string Campo(string valor)
    {
        if (valor.Length == 0) return string.Empty;
        var precisa = valor.Contains(SeparadorCsv) || valor.Contains('"') || valor.Contains('\n') || valor.Contains('\r');
        return precisa ? $"\"{valor.Replace("\"", "\"\"")}\"" : valor;
    }

    /// <summary>Nome do arquivo baixado: <c>auditoria-2026-12-06.csv</c>.</summary>
    public static string NomeArquivoCsv(string? timezone) =>
        $"auditoria-{FusoHorario.AgoraLocal(timezone):yyyy-MM-dd}.csv";
}
