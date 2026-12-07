using MareAuto.Infrastructure.Services.Niveis;

namespace MareAuto.Tests.Niveis;

/// <summary>
/// O avaliador de regra dos níveis (NIVEIS.md) é usado por TRÊS coisas — escada do cliente, marca
/// Cliente+ e requisitos da equipe —, então o que ele decide aqui é o que a oficina vê em todas as
/// telas. Os dois comportamentos menos óbvios estão travados de propósito:
///
/// 1. **Regra vazia NÃO bate.** Se batesse, criar um degrau antes de escrever a condição jogaria a
///    oficina inteira nele, e a marca Cliente+ (que nasce sem regra, manual) marcaria todo mundo.
/// 2. **Campo que não existe é condição falsa, não erro.** A oficina desligar o Financeiro tira
///    `inadimplente` e `valorGasto12m` do dicionário; o cálculo do nível não pode quebrar por isso.
/// </summary>
public class RegrasDeNivelTests
{
    private static readonly string[] Campos =
        ["servicos12m", "valorGasto12m", "inadimplente", "npsMedio", "aderenciaPreventiva", "veiculosAtivos", "cidade"];

    private static Dictionary<string, object?> Metricas(params (string Campo, object? Valor)[] pares)
    {
        var d = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (campo, valor) in pares) d[campo] = valor;
        return d;
    }

    // ───────────────────────── O que não bate ─────────────────────────

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{}")]
    [InlineData("""{"modo":"e","condicoes":[]}""")]
    [InlineData("isto não é json")]
    public void Regra_vazia_ou_ilegivel_nunca_bate(string? json)
    {
        Assert.False(RegrasDeNivel.Bate(json, Metricas(("servicos12m", 99), ("valorGasto12m", 99999m))));
    }

    [Fact]
    public void Campo_que_nao_existe_nas_metricas_e_condicao_falsa_e_nao_erro()
    {
        // Oficina com o módulo financeiro DESLIGADO: `inadimplente` não entra no dicionário.
        var semFinanceiro = Metricas(("servicos12m", 10));

        var regra = """{"modo":"e","condicoes":[{"campo":"servicos12m","op":">=","valor":3},{"campo":"inadimplente","op":"=","valor":false}]}""";

        Assert.False(RegrasDeNivel.Bate(regra, semFinanceiro));

        // E com o campo presente, bate — ou seja, o que faltava era o dado, não a regra.
        Assert.True(RegrasDeNivel.Bate(regra, Metricas(("servicos12m", 10), ("inadimplente", false))));
    }

    // ───────────────────────── E / OU ─────────────────────────

    [Fact]
    public void Regra_padrao_do_Cliente_Prata_bate_pelos_dois_caminhos()
    {
        // NIVEIS §1.3: 3 serviços em 12 meses OU gasto >= 2000; e não inadimplente.
        var regra = """
        {"modo":"e","condicoes":[
            {"modo":"ou","condicoes":[
                {"campo":"servicos12m","op":">=","valor":3},
                {"campo":"valorGasto12m","op":">=","valor":2000}
            ]},
            {"campo":"inadimplente","op":"=","valor":false}
        ]}
        """;

        Assert.True(RegrasDeNivel.Bate(regra, Metricas(("servicos12m", 3), ("valorGasto12m", 100m), ("inadimplente", false))));
        Assert.True(RegrasDeNivel.Bate(regra, Metricas(("servicos12m", 1), ("valorGasto12m", 2000m), ("inadimplente", false))));
        Assert.False(RegrasDeNivel.Bate(regra, Metricas(("servicos12m", 1), ("valorGasto12m", 100m), ("inadimplente", false))));

        // Inadimplente derruba, mesmo com o "ou" satisfeito: é um "e" por cima.
        Assert.False(RegrasDeNivel.Bate(regra, Metricas(("servicos12m", 9), ("valorGasto12m", 9000m), ("inadimplente", true))));
    }

    [Fact]
    public void Grupo_alem_da_profundidade_maxima_nao_bate_em_vez_de_estourar()
    {
        var fundo = """
        {"modo":"e","condicoes":[{"modo":"e","condicoes":[{"modo":"ou","condicoes":[{"campo":"servicos12m","op":">=","valor":1}]}]}]}
        """;

        Assert.False(RegrasDeNivel.Bate(fundo, Metricas(("servicos12m", 50))));
    }

    // ───────────────────────── Tipos ─────────────────────────

    [Theory]
    [InlineData(">=", 2000, 2000, true)]
    [InlineData(">=", 2000, 1999.99, false)]
    [InlineData(">", 2000, 2000, false)]
    [InlineData("<=", 2000, 2000, true)]
    [InlineData("<", 2000, 1999, true)]
    [InlineData("=", 2000, 2000, true)]
    [InlineData("!=", 2000, 2000, false)]
    public void Numero_compara_em_decimal_sem_perder_centavo(string op, decimal alvo, double atual, bool esperado)
    {
        var regra = $"{{\"campo\":\"valorGasto12m\",\"op\":\"{op}\",\"valor\":{alvo}}}";
        Assert.Equal(esperado, RegrasDeNivel.Bate(regra, Metricas(("valorGasto12m", (decimal)atual))));
    }

    [Fact]
    public void Booleano_aceita_igual_e_diferente_e_ignora_operador_de_ordem()
    {
        Assert.True(RegrasDeNivel.Bate("""{"campo":"inadimplente","op":"=","valor":false}""", Metricas(("inadimplente", false))));
        Assert.True(RegrasDeNivel.Bate("""{"campo":"inadimplente","op":"!=","valor":true}""", Metricas(("inadimplente", false))));
        Assert.False(RegrasDeNivel.Bate("""{"campo":"inadimplente","op":"=","valor":false}""", Metricas(("inadimplente", true))));
    }

    [Fact]
    public void Texto_compara_sem_diferenciar_caixa_e_tem_contem()
    {
        Assert.True(RegrasDeNivel.Bate("""{"campo":"cidade","op":"=","valor":"fortaleza"}""", Metricas(("cidade", "Fortaleza"))));
        Assert.True(RegrasDeNivel.Bate("""{"campo":"cidade","op":"contem","valor":"forta"}""", Metricas(("cidade", "Fortaleza"))));
        Assert.False(RegrasDeNivel.Bate("""{"campo":"cidade","op":">=","valor":"Fortaleza"}""", Metricas(("cidade", "Fortaleza"))));
    }

    [Fact]
    public void Valor_do_json_nao_chega_como_JsonElement()
    {
        // Sem o conversor, `object? Valor` guardaria um JsonElement e TODA comparação numérica cairia
        // no ramo de texto — a regra passaria a não bater nunca, sem erro nenhum.
        var no = RegrasDeNivel.Ler("""{"campo":"servicos12m","op":">=","valor":3}""");

        Assert.NotNull(no);
        Assert.IsType<decimal>(no.Valor);
        Assert.True(RegrasDeNivel.Bate(no, Metricas(("servicos12m", 4))));
    }

    [Fact]
    public void Ida_e_volta_pelo_json_preserva_a_regra()
    {
        var original = RegrasDeNivel.Ler("""{"modo":"ou","condicoes":[{"campo":"npsMedio","op":">=","valor":9},{"campo":"inadimplente","op":"=","valor":false}]}""");
        var volta = RegrasDeNivel.Ler(RegrasDeNivel.Gravar(original));

        Assert.True(RegrasDeNivel.Bate(volta, Metricas(("npsMedio", 10m), ("inadimplente", true))));
        Assert.True(RegrasDeNivel.Bate(volta, Metricas(("npsMedio", 1m), ("inadimplente", false))));
        Assert.False(RegrasDeNivel.Bate(volta, Metricas(("npsMedio", 1m), ("inadimplente", true))));
    }

    // ───────────────────────── Conferência (o PUT recusa antes de gravar) ─────────────────────────

    [Fact]
    public void Campo_fora_do_catalogo_e_recusado_com_o_nome_errado_na_mensagem()
    {
        var r = RegrasDeNivel.ConferirJson("""{"campo":"servicos_12m","op":">=","valor":3}""", Campos);

        Assert.False(r.Ok);
        Assert.Contains("servicos_12m", r.Erro);
    }

    [Theory]
    [InlineData("""{"campo":"servicos12m","op":"entre","valor":3}""", "entre")]
    [InlineData("""{"campo":"","op":">=","valor":3}""", "sem campo")]
    [InlineData("""{"campo":"servicos12m","op":">=","valor":null}""", "sem valor")]
    [InlineData("""{"modo":"talvez","condicoes":[{"campo":"servicos12m","op":">=","valor":1}]}""", "talvez")]
    public void Regra_mal_formada_e_recusada_dizendo_o_que_esta_errado(string json, string pedacoDaMensagem)
    {
        var r = RegrasDeNivel.ConferirJson(json, Campos);

        Assert.False(r.Ok);
        Assert.Contains(pedacoDaMensagem, r.Erro);
    }

    [Fact]
    public void Json_ilegivel_e_recusado_na_gravacao_mesmo_valendo_sem_regra_na_leitura()
    {
        Assert.False(RegrasDeNivel.ConferirJson("{isto não fecha", Campos).Ok);
        // Vazio é "sem regra", e sem regra é gravável (a marca Cliente+ nasce assim).
        Assert.True(RegrasDeNivel.ConferirJson("", Campos).Ok);
        Assert.True(RegrasDeNivel.ConferirJson(null, Campos).Ok);
    }

    [Fact]
    public void Regra_gigante_e_recusada()
    {
        var condicoes = string.Join(",", Enumerable.Range(0, RegrasDeNivel.MaximoDeCondicoes + 1)
            .Select(_ => """{"campo":"servicos12m","op":">=","valor":1}"""));

        var r = RegrasDeNivel.ConferirJson($"{{\"modo\":\"e\",\"condicoes\":[{condicoes}]}}", Campos);

        Assert.False(r.Ok);
        Assert.Contains("condições", r.Erro);
    }

    // ───────────────────────── Texto para o histórico ─────────────────────────

    [Fact]
    public void Descreve_a_regra_em_portugues_para_o_historico()
    {
        var rotulos = new Dictionary<string, string>
        {
            ["servicos12m"] = "Serviços em 12 meses",
            ["valorGasto12m"] = "Gasto em 12 meses",
            ["inadimplente"] = "Inadimplente",
        };

        var regra = RegrasDeNivel.Ler("""
        {"modo":"e","condicoes":[
            {"modo":"ou","condicoes":[{"campo":"servicos12m","op":">=","valor":3},{"campo":"valorGasto12m","op":">=","valor":2000}]},
            {"campo":"inadimplente","op":"=","valor":false}
        ]}
        """);

        var texto = RegrasDeNivel.Descrever(regra, rotulos);

        // O histórico guarda TEXTO porque a régua muda: só o id do degrau viraria histórico sem sentido.
        Assert.Equal("(Serviços em 12 meses ≥ 3 ou Gasto em 12 meses ≥ 2000) e não inadimplente", texto);
    }

    // ── Os dois defeitos que o agente do lado cliente achou neste arquivo ──

    [Fact]
    public void Regra_vazia_gravada_como_chaves_vazias_e_ACEITA_na_conferencia()
    {
        // `Gravar(null)` escreve "{}", que é como "sem regra" vai para o banco — e é o padrão da
        // marca Cliente+. A conferência recusava isso como "condição sem campo": salvar o caso mais
        // comum que existe falhava.
        Assert.Equal("{}", RegrasDeNivel.Gravar(null));

        var r = RegrasDeNivel.ConferirJson("{}", Campos);
        Assert.True(r.Ok);
        Assert.Equal(0, r.Condicoes);

        // E continua não batendo: aceitar para gravar não é passar a valer.
        Assert.False(RegrasDeNivel.Bate("{}", Metricas(("servicos12m", 99))));
    }

    [Fact]
    public void Ler_separa_sem_regra_de_regra_ilegivel()
    {
        Assert.True(RegrasDeNivel.TentarLer("{}", out var vazia));
        Assert.Null(vazia);

        Assert.True(RegrasDeNivel.TentarLer(null, out var nula));
        Assert.Null(nula);

        // Ilegível é FALSO — é o que faz a mensagem de erro falar de formato em vez de campo.
        Assert.False(RegrasDeNivel.TentarLer("{isto não fecha", out _));
    }

    [Fact]
    public void Ida_e_volta_de_regra_vazia_fecha_em_null()
    {
        Assert.Null(RegrasDeNivel.Ler(RegrasDeNivel.Gravar(null)));
    }

    [Fact]
    public void Booleano_com_diferente_nao_inverte_o_texto_do_historico()
    {
        var rotulos = new Dictionary<string, string> { ["inadimplente"] = "Inadimplente" };

        // "!= false" quer dizer "É inadimplente". O texto dizia "não inadimplente" — invertido no
        // único lugar que explica ao dono por que o nível do cliente mudou.
        Assert.Equal("Inadimplente", RegrasDeNivel.Descrever(RegrasDeNivel.Ler("""{"campo":"inadimplente","op":"!=","valor":false}"""), rotulos));
        Assert.Equal("não inadimplente", RegrasDeNivel.Descrever(RegrasDeNivel.Ler("""{"campo":"inadimplente","op":"!=","valor":true}"""), rotulos));
        Assert.Equal("não inadimplente", RegrasDeNivel.Descrever(RegrasDeNivel.Ler("""{"campo":"inadimplente","op":"=","valor":false}"""), rotulos));
        Assert.Equal("Inadimplente", RegrasDeNivel.Descrever(RegrasDeNivel.Ler("""{"campo":"inadimplente","op":"=","valor":true}"""), rotulos));
    }
}
