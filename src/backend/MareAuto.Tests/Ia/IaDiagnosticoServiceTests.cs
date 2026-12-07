using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Ai;

namespace MareAuto.Tests.Ia;

/// <summary>
/// IA-01 — queixa → diagnóstico estruturado (IA.md §4).
///
/// O que estes testes defendem: a tela do mecânico NUNCA fica pior por causa da IA. Resposta boa é
/// aproveitada; resposta inventada é normalizada para as listas fechadas do documento; resposta
/// inútil, IA desligada, sem crédito e provedor fora do ar caem no mesmo fallback determinístico,
/// que entrega os mesmos campos a partir das pistas da queixa.
/// </summary>
public class IaDiagnosticoServiceTests
{
    private const string Queixa = "Barulho ao frear e o pedal está baixo. Range quando freio forte.";

    private const string RespostaBoa = """
        {
          "sintomas": ["Rangido ao frear", "Pedal baixo"],
          "sistemasProvaveis": ["freios"],
          "hipoteses": [
            { "descricao": "Pastilhas no fim do curso", "probabilidade": "alta" },
            { "descricao": "Disco empenado", "probabilidade": "media" }
          ],
          "verificacoesRecomendadas": ["Medir espessura das pastilhas", "Conferir disco e fluido"],
          "urgencia": "alta",
          "perguntasAoCliente": ["O barulho aparece com o freio frio?", "O pedal vai ao fundo?"]
        }
        """;

    private static async Task<(IaBanco Banco, IaBanco.Servicos S, IaContextoDaOs Ctx)> MontarAsync(
        IaBanco.KyLlmFake? ia = null, IaEstado? estado = null)
    {
        var banco = new IaBanco(Queixa);
        var db = banco.Novo();
        var s = banco.Montar(db, ia, estado);
        var ctx = await banco.ContextoAsync(s);
        return (banco, s, ctx);
    }

    // ───────────────────────── Caminho com IA ─────────────────────────

    [Fact]
    public async Task Resposta_valida_vira_diagnostico_estruturado()
    {
        var (banco, s, ctx) = await MontarAsync(new IaBanco.KyLlmFake { Resposta = RespostaBoa });
        using var _d = banco;

        var r = await s.Diagnostico.EstruturarAsync(ctx, Queixa, CancellationToken.None);

        Assert.False(r.Fallback);
        Assert.Null(r.Motivo);
        Assert.Equal(["Rangido ao frear", "Pedal baixo"], r.Sintomas);
        Assert.Equal(["freios"], r.SistemasProvaveis);
        Assert.Equal(2, r.Hipoteses.Count);
        Assert.Equal("Pastilhas no fim do curso", r.Hipoteses[0].Descricao);
        Assert.Equal("alta", r.Hipoteses[0].Probabilidade);
        Assert.Equal("alta", r.Urgencia);
        Assert.Equal(2, r.PerguntasAoCliente.Count);
        Assert.Null(r.PrioridadeSugerida);
    }

    [Fact]
    public async Task Chamada_usa_o_caso_de_uso_a_temperatura_e_o_timeout_de_IA_md()
    {
        var ia = new IaBanco.KyLlmFake { Resposta = RespostaBoa };
        var (banco, s, ctx) = await MontarAsync(ia);
        using var _d = banco;

        await s.Diagnostico.EstruturarAsync(ctx, Queixa, CancellationToken.None);

        Assert.Equal(AiUseCase.Diagnosis, ia.Usos[0]);
        Assert.Equal(IaDiagnosticoService.Temperatura, ia.Opcoes[0].Temperature);
        Assert.Equal(IaDiagnosticoService.Timeout, ia.Opcoes[0].Timeout);
        // max_tokens ausente por padrão (IA.md §0 e §1).
        Assert.Null(ia.Opcoes[0].MaxTokens);
        Assert.Equal(IaPrompts.Diagnostico, ia.Sistemas[0]);
    }

    [Fact]
    public async Task Urgencia_nao_dirigir_sugere_prioridade_urgente()
    {
        var resposta = """
            {"sintomas":["Pedal vai ao fundo"],"sistemasProvaveis":["freios"],
             "hipoteses":[{"descricao":"Vazamento no sistema de freio","probabilidade":"alta"}],
             "verificacoesRecomendadas":["Procurar vazamento nas linhas"],
             "urgencia":"nao_dirigir","perguntasAoCliente":[]}
            """;
        var (banco, s, ctx) = await MontarAsync(new IaBanco.KyLlmFake { Resposta = resposta });
        using var _d = banco;

        var r = await s.Diagnostico.EstruturarAsync(ctx, Queixa, CancellationToken.None);

        Assert.Equal("nao_dirigir", r.Urgencia);
        // SUGERE: quem muda a prioridade da OS é a pessoa, pelo endpoint do módulo `os`.
        Assert.Equal(ServiceOrderPriority.Urgent, r.PrioridadeSugerida);
    }

    [Theory]
    [InlineData("motor_de_arranque")]   // não está na lista fechada de IA.md §4
    [InlineData("powertrain")]
    [InlineData("")]
    public async Task Sistema_fora_da_lista_fechada_vira_outro(string sistema)
    {
        var resposta = $$"""
            {"sintomas":["x"],"sistemasProvaveis":["{{sistema}}"],"hipoteses":[],
             "verificacoesRecomendadas":["Conferir"],"urgencia":"media","perguntasAoCliente":[]}
            """;
        var (banco, s, ctx) = await MontarAsync(new IaBanco.KyLlmFake { Resposta = resposta });
        using var _d = banco;

        var r = await s.Diagnostico.EstruturarAsync(ctx, Queixa, CancellationToken.None);

        Assert.False(r.Fallback);
        Assert.All(r.SistemasProvaveis, valor => Assert.Contains(valor, IaTermos.Sistemas));
    }

    [Theory]
    [InlineData("urgentissimo")]
    [InlineData("critical")]
    public async Task Urgencia_fora_da_lista_fechada_vira_media(string urgencia)
    {
        var resposta = $$"""
            {"sintomas":["x"],"sistemasProvaveis":["freios"],"hipoteses":[],
             "verificacoesRecomendadas":["Conferir"],"urgencia":"{{urgencia}}","perguntasAoCliente":[]}
            """;
        var (banco, s, ctx) = await MontarAsync(new IaBanco.KyLlmFake { Resposta = resposta });
        using var _d = banco;

        var r = await s.Diagnostico.EstruturarAsync(ctx, Queixa, CancellationToken.None);

        Assert.Equal("media", r.Urgencia);
        Assert.Null(r.PrioridadeSugerida);
    }

    [Fact]
    public async Task Hipotese_sem_probabilidade_recebe_media_e_nao_invalida_a_resposta()
    {
        var resposta = """
            {"sintomas":["x"],"sistemasProvaveis":["freios"],
             "hipoteses":[{"descricao":"Pastilha gasta"},"Disco empenado"],
             "verificacoesRecomendadas":["Medir pastilha"],"urgencia":"media","perguntasAoCliente":[]}
            """;
        var (banco, s, ctx) = await MontarAsync(new IaBanco.KyLlmFake { Resposta = resposta });
        using var _d = banco;

        var r = await s.Diagnostico.EstruturarAsync(ctx, Queixa, CancellationToken.None);

        Assert.False(r.Fallback);
        Assert.Equal(2, r.Hipoteses.Count);
        Assert.All(r.Hipoteses, h => Assert.Contains(h.Probabilidade, IaTermos.Probabilidades));
    }

    [Fact]
    public async Task Listas_sao_limitadas_para_a_tela_nao_virar_rolagem_infinita()
    {
        var muitas = string.Join(",", Enumerable.Range(1, 40).Select(i => $"\"sintoma {i}\""));
        var resposta = $$"""
            {"sintomas":[{{muitas}}],"sistemasProvaveis":["freios","motor","suspensao","eletrica","direcao","outro"],
             "hipoteses":[],"verificacoesRecomendadas":[{{muitas}}],"urgencia":"media",
             "perguntasAoCliente":[{{muitas}}]}
            """;
        var (banco, s, ctx) = await MontarAsync(new IaBanco.KyLlmFake { Resposta = resposta });
        using var _d = banco;

        var r = await s.Diagnostico.EstruturarAsync(ctx, Queixa, CancellationToken.None);

        Assert.True(r.Sintomas.Count <= IaDiagnosticoService.MaximoDeSintomas);
        Assert.True(r.SistemasProvaveis.Count <= IaDiagnosticoService.MaximoDeSistemas);
        Assert.True(r.VerificacoesRecomendadas.Count <= IaDiagnosticoService.MaximoDeVerificacoes);
        Assert.True(r.PerguntasAoCliente.Count <= IaDiagnosticoService.MaximoDePerguntas);
    }

    // ───────────────────────── Nada bloqueia o trabalho ─────────────────────────

    [Fact]
    public async Task Sem_chave_nem_chama_a_ia_e_devolve_fallback_com_motivo()
    {
        var ia = new IaBanco.KyLlmFake { Configurado = false, Resposta = RespostaBoa };
        var (banco, s, ctx) = await MontarAsync(ia);
        using var _d = banco;

        var r = await s.Diagnostico.EstruturarAsync(ctx, Queixa, CancellationToken.None);

        Assert.Equal(0, ia.Chamadas);
        Assert.True(r.Fallback);
        Assert.False(string.IsNullOrWhiteSpace(r.Motivo));
        // E a tela segue útil: o fallback traz o que inspecionar.
        Assert.NotEmpty(r.VerificacoesRecomendadas);
    }

    [Fact]
    public async Task Uso_desligado_no_card_nem_chama_a_ia()
    {
        var ia = new IaBanco.KyLlmFake { Resposta = RespostaBoa };
        var desligado = new IaEstado(true, Diagnostico: false, Orcamento: true, Mensagens: true, "kyllm-rapido", null);
        var (banco, s, ctx) = await MontarAsync(ia, desligado);
        using var _d = banco;

        var r = await s.Diagnostico.EstruturarAsync(ctx, Queixa, CancellationToken.None);

        Assert.Equal(0, ia.Chamadas);
        Assert.True(r.Fallback);
        Assert.Contains("desligado", r.Motivo);
    }

    [Theory]
    [InlineData("creditos_esgotados")]
    [InlineData("timeout")]
    [InlineData("provedor_indisponivel")]
    [InlineData("json_invalido")]
    public async Task Falha_da_ia_cai_no_fallback_sem_erro_ao_usuario(string codigo)
    {
        var (banco, s, ctx) = await MontarAsync(new IaBanco.KyLlmFake { ErroCodigo = codigo });
        using var _d = banco;

        var r = await s.Diagnostico.EstruturarAsync(ctx, Queixa, CancellationToken.None);

        Assert.True(r.Fallback);
        Assert.False(string.IsNullOrWhiteSpace(r.Motivo));
        Assert.EndsWith(".", r.Motivo);
    }

    [Fact]
    public async Task Resposta_sem_nada_de_util_cai_no_fallback()
    {
        var (banco, s, ctx) = await MontarAsync(new IaBanco.KyLlmFake
        {
            Resposta = """{"sintomas":[],"sistemasProvaveis":[],"hipoteses":[],"verificacoesRecomendadas":[]}""",
        });
        using var _d = banco;

        var r = await s.Diagnostico.EstruturarAsync(ctx, Queixa, CancellationToken.None);

        Assert.True(r.Fallback);
        Assert.NotEmpty(r.VerificacoesRecomendadas);
    }

    [Fact]
    public async Task Queixa_vazia_nao_chama_a_ia_e_pede_o_relato()
    {
        var ia = new IaBanco.KyLlmFake { Resposta = RespostaBoa };
        var (banco, s, ctx) = await MontarAsync(ia);
        using var _d = banco;

        var r = await s.Diagnostico.EstruturarAsync(ctx, "   ", CancellationToken.None);

        Assert.Equal(0, ia.Chamadas);
        Assert.True(r.Fallback);
        Assert.Contains("relato", r.Motivo);
    }

    // ───────────────────────── Fallback determinístico ─────────────────────────

    [Fact]
    public void Fallback_usa_as_pistas_da_queixa_para_sistema_verificacoes_e_perguntas()
    {
        var r = IaDiagnosticoService.Fallback("Está fazendo barulho ao frear e o pedal está baixo", null);

        Assert.True(r.Fallback);
        Assert.Contains("freios", r.SistemasProvaveis);
        Assert.Contains(r.VerificacoesRecomendadas, v => v.Contains("pastilha", StringComparison.OrdinalIgnoreCase));
        Assert.NotEmpty(r.PerguntasAoCliente);
        // Sem IA não se chuta causa: hipótese é laudo, e laudo é do mecânico.
        Assert.Empty(r.Hipoteses);
    }

    [Fact]
    public void Fallback_de_queixa_sem_pista_entrega_a_inspecao_geral()
    {
        var r = IaDiagnosticoService.Fallback("O carro está estranho", null);

        Assert.True(r.Fallback);
        Assert.Empty(r.SistemasProvaveis);
        Assert.Equal(IaTermos.VerificacoesGerais.Length, r.VerificacoesRecomendadas.Count);
        Assert.NotEmpty(r.PerguntasAoCliente);
    }

    [Fact]
    public void Fallback_cobre_todas_as_pistas_do_vocabulario_de_balcao()
    {
        foreach (var pista in IaTermos.Pistas)
        {
            var queixa = $"O cliente disse: {pista.Pistas[0]} no carro";
            var r = IaDiagnosticoService.Fallback(queixa, null);

            Assert.NotEmpty(r.VerificacoesRecomendadas);
            Assert.NotEmpty(r.Sintomas);
            Assert.Contains(r.Urgencia, IaTermos.Urgencias);
            Assert.All(r.SistemasProvaveis, sistema => Assert.Contains(sistema, IaTermos.Sistemas));
        }
    }

    [Fact]
    public void Validador_publico_aceita_resposta_crua_sem_rede()
    {
        var banco = new IaBanco(Queixa);
        using var _d = banco;
        var s = banco.Montar(banco.Novo());

        using var json = System.Text.Json.JsonDocument.Parse(RespostaBoa);
        var r = s.Diagnostico.Interpretar(new KyLlmResult(true, json, null, 10, 10, 1, false), Queixa);

        Assert.False(r.Fallback);
        Assert.Equal("alta", r.Urgencia);
    }
}
