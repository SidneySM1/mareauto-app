using System.Text.Json;
using MareAuto.Infrastructure.Services.NiveisEquipe;

namespace MareAuto.API.Endpoints.NiveisEquipe;

/// <summary>
/// Códigos de erro do módulo <c>niveis</c> (API §24). Nascem aqui como constante local porque
/// <c>Erros.Codigos</c> ainda não os tem — é o mesmo caminho que <c>orcamento</c>, <c>estoque</c> e
/// <c>radar</c> percorreram, e está anotado no relatório para o integrador movê-los. As strings são
/// EXATAMENTE as da tabela: migrar depois é trocar a referência, nunca o comportamento.
/// </summary>
internal static class CodigosDeNiveis
{
    public const string NiveisDesligado = "niveis_desligado";
    public const string MotivoObrigatorio = "motivo_obrigatorio";
    public const string RegraInvalida = "regra_invalida";
    public const string DegrauBaseObrigatorio = "degrau_base_obrigatorio";
    public const string DegrauEmUso = "degrau_em_uso";
}

/// <summary>
/// Ponte entre o JSON guardado como TEXTO (<c>RequirementsJson</c>, <c>EffectsJson</c>) e o JSON que
/// entra e sai da API como OBJETO. Sem isto, <c>requisitos</c> chegaria ao front como uma string com
/// JSON dentro, e a tela do editor de regra teria de dar <c>JSON.parse</c> num campo de resposta —
/// contrato ruim, e o tipo de coisa que quebra em silêncio quando alguém esquece.
/// </summary>
internal static class JsonBruto
{
    /// <summary>Texto guardado → elemento JSON. Vazio ou ilegível vira <c>null</c> (nunca lança).</summary>
    public static JsonElement? Ler(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            // Clone sobrevive ao descarte do documento — sem ele, o elemento devolvido aponta para
            // um buffer já liberado e a serialização da resposta falha de forma obscura.
            return doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Elemento JSON do corpo → texto para gravar. <c>null</c>/<c>undefined</c> viram <c>null</c>.</summary>
    public static string? Texto(JsonElement? valor) =>
        valor is { ValueKind: not (JsonValueKind.Undefined or JsonValueKind.Null) } elemento
            ? elemento.GetRawText()
            : null;
}

// ───────────────────────── Comuns ─────────────────────────

/// <summary>
/// A faixa saudável de uma métrica (NIVEIS §3.2). Vai no DTO porque a tela mostra a FAIXA, e não uma
/// seta de "quanto maior/menor, melhor" — é a diferença entre medir qualidade e premiar pressa.
/// </summary>
public sealed record FaixaResponse(decimal De, decimal Ate);

/// <summary>O selo do nível: o mínimo para desenhar a etiqueta.</summary>
public sealed record SeloDoNivelResponse(Guid Id, string Nome, string? Cor, int Ordem);

// ───────────────────────── Régua (API §25.1) ─────────────────────────

/// <summary>Um campo do editor de regra. A tela monta o editor a partir desta lista, sem lista fixa no front.</summary>
public sealed record MetricaDoCatalogoResponse(
    string Campo, string Rotulo, string Tipo, string? Unidade,
    decimal? Alvo, FaixaResponse? Faixa, int Peso, bool Invertido);

/// <summary>Um degrau na resposta da régua.</summary>
public sealed record NivelDaEquipeResponse(
    Guid Id, string Nome, int Ordem, string? Cor,
    JsonElement? Requisitos, JsonElement? Efeitos, bool Ativo, int Pessoas);

/// <summary><c>GET /api/niveis/equipe/config</c> e resposta do <c>PUT</c> da escada.</summary>
public sealed record ConfigDaEquipeResponse(
    bool Ligado,
    bool RankingPublico,
    IReadOnlyList<NivelDaEquipeResponse> Niveis,
    IReadOnlyList<MetricaDoCatalogoResponse> Metricas,
    DateTime? CalculadoEm);

/// <summary>Um degrau como a tela manda. <c>Id</c> nulo = degrau novo.</summary>
public sealed record NivelDaEquipeRequest(
    Guid? Id, string? Nome, int Ordem, string? Cor,
    JsonElement? Requisitos, JsonElement? Efeitos, bool? Ativo);

/// <summary><c>PUT /api/niveis/equipe/niveis</c> — a escada INTEIRA de uma vez (API §25.1).</summary>
public sealed record SalvarNiveisDaEquipeRequest(List<NivelDaEquipeRequest>? Niveis);

/// <summary><c>PUT /api/niveis/equipe/ranking</c> — o mural (NIVEIS §3.4, opt-in).</summary>
public sealed record RankingDaEquipeRequest(bool? Publico);

public sealed record RankingDaEquipeResponse(bool RankingPublico);

// ───────────────────────── Lista e detalhe (API §25.3) ─────────────────────────

/// <summary>Uma linha da lista da equipe.</summary>
public sealed record LinhaDaEquipeResponse(
    Guid UserId, string Nome, string Papel, string PapelRotulo, string? AvatarUrl,
    SeloDoNivelResponse? Nivel, int Pontos, DateTime? NivelDesde, DateTime? CalculadoEm,
    bool QuedaPendente, bool SouEu);

/// <summary>
/// <c>GET /api/niveis/equipe</c>. <see cref="VejoTodos"/> diz à tela se a lista é a equipe inteira ou
/// só a própria linha — sem isso, quem recebe uma linha só não tem como saber se a oficina tem um
/// mecânico ou se o recorte de privacidade está agindo.
/// </summary>
public sealed record ListaDaEquipeResponse(
    IReadOnlyList<LinhaDaEquipeResponse> Items, int Total, bool RankingPublico, bool VejoTodos);

/// <summary>Uma métrica com a conta aberta (API §25.3: <c>{campo, rotulo, valor, alvo, faixa, peso, conta}</c>).</summary>
public sealed record MetricaDaPessoaResponse(
    string Campo, string Rotulo, decimal? Valor, string Tipo, string? Unidade,
    decimal? Alvo, FaixaResponse? Faixa, int Peso, bool Invertido, string Conta);

/// <summary>O degrau seguinte e o que ainda falta para alcançá-lo.</summary>
public sealed record ProximoNivelResponse(
    Guid Id, string Nome, string? Cor, int Ordem, string Requisito, IReadOnlyList<string> Faltam);

/// <summary>Queda que o cálculo sugeriu e espera confirmação humana (NIVEIS §3.4).</summary>
public sealed record QuedaSugeridaResponse(
    Guid NivelId, string Nome, string? Cor, int Ordem, string Motivo, DateTime SugeridoEm);

public sealed record ItemDoHistoricoResponse(
    string? De, string? Para, string Motivo, bool Automatico, string Por, DateTime Em);

/// <summary>
/// <c>GET /api/niveis/equipe/{userId}</c>. <see cref="Historico"/> vem vazio para quem não é Dono,
/// Gerente nem a própria pessoa (ver o resumo de <c>NiveisEquipeEndpoints</c>).
/// </summary>
public sealed record DetalheDaEquipeResponse(
    Guid UserId,
    string Nome,
    string Papel,
    string PapelRotulo,
    string? AvatarUrl,
    SeloDoNivelResponse? Nivel,
    int Pontos,
    DateTime? NivelDesde,
    DateTime? CalculadoEm,
    int JanelaDias,
    ProximoNivelResponse? Proximo,
    QuedaSugeridaResponse? Pendente,
    IReadOnlyList<MetricaDaPessoaResponse> Metricas,
    IReadOnlyList<ItemDoHistoricoResponse> Historico,
    string? Observacao,
    bool SouEu);

/// <summary>Uma linha de <c>GET /api/niveis/equipe/pendentes</c>.</summary>
public sealed record PendenteDaEquipeResponse(
    Guid UserId, string Nome, string Papel, string PapelRotulo,
    SeloDoNivelResponse? De, QuedaSugeridaResponse Para, int Pontos);

public sealed record PendentesDaEquipeResponse(IReadOnlyList<PendenteDaEquipeResponse> Items, int Total);

/// <summary><c>POST /api/niveis/equipe/{userId}/nivel</c> — aplica subida ou confirma queda. Motivo obrigatório.</summary>
public sealed record AplicarNivelRequest(Guid? NivelId, string? Motivo);

// ───────────────────────── Mapas ─────────────────────────

/// <summary>Serviço → DTO. Num lugar só, para as quatro rotas que devolvem nível não divergirem.</summary>
internal static class MapasDaEquipe
{
    public static FaixaResponse? Faixa(MetricasDaEquipe.FaixaSaudavel? faixa) =>
        faixa is null ? null : new FaixaResponse(faixa.De, faixa.Ate);

    public static SeloDoNivelResponse? Selo(NivelDaEquipe? nivel) =>
        nivel is null ? null : new SeloDoNivelResponse(nivel.NivelId, nivel.Nome, nivel.Cor, nivel.Ordem);

    public static IReadOnlyList<MetricaDoCatalogoResponse> Catalogo() =>
        MetricasDaEquipe.Catalogo
            .Select(c => new MetricaDoCatalogoResponse(
                c.Campo, c.Rotulo, c.Tipo, c.Unidade, c.Alvo, Faixa(c.Faixa), c.Peso, c.Invertido))
            .ToList();

    public static ConfigDaEquipeResponse Config(ConfigDaEquipe config) =>
        new(config.Ligado,
            config.RankingPublico,
            config.Niveis.Select(n => new NivelDaEquipeResponse(
                n.Id, n.Nome, n.Ordem, n.Cor,
                JsonBruto.Ler(n.RequisitosJson), JsonBruto.Ler(n.EfeitosJson),
                n.Ativo, n.Pessoas)).ToList(),
            Catalogo(),
            config.CalculadoEm);

    public static QuedaSugeridaResponse Queda(QuedaSugerida queda) =>
        new(queda.NivelId, queda.Nome, queda.Cor, queda.Ordem, queda.Motivo, queda.SugeridoEm);

    public static MetricaDaPessoaResponse Metrica(MetricasDaEquipe.LinhaDeMetrica linha) =>
        new(linha.Campo, linha.Rotulo, linha.Valor, linha.Tipo, linha.Unidade,
            linha.Alvo, Faixa(linha.Faixa), linha.Peso, linha.Invertido, linha.Conta);
}
