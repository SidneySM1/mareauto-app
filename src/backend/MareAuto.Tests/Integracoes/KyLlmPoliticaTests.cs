using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Ai;
using MareAuto.Infrastructure.Services.Integrations;

namespace MareAuto.Tests.Integracoes;

/// <summary>
/// Política do cliente de IA (IA.md §0; APIS-VERIFICADAS §7): quando repetir, como ler a resposta,
/// o piso de <c>max_tokens</c>, o mapa de códigos de erro e a chave de teste.
/// </summary>
public sealed class KyLlmPoliticaTests
{
    // ── Retry ───────────────────────────────────────────────────────────────

    [Fact]
    public void Repete_em_429_limite_gateway() =>
        Assert.True(KyLlmClient.Repetivel(429, "limite_gateway"));

    [Fact]
    public void Nao_repete_em_429_teto_diario() =>
        Assert.False(KyLlmClient.Repetivel(429, "teto_diario"));

    [Theory]
    [InlineData(500)]
    [InlineData(502)]
    [InlineData(503)]
    public void Repete_em_5xx(int status) =>
        Assert.True(KyLlmClient.Repetivel(status, "provedor_indisponivel"));

    [Theory]
    [InlineData(400, "requisicao_recusada")]
    [InlineData(401, "chave_invalida")]
    [InlineData(402, "creditos_esgotados")]
    [InlineData(404, "rota_inexistente")]
    public void Nao_repete_em_erro_de_configuracao_ou_credito(int status, string codigo) =>
        Assert.False(KyLlmClient.Repetivel(status, codigo));

    [Theory]
    [InlineData("rede")]
    [InlineData("timeout")]
    public void Repete_em_falha_de_rede_e_timeout(string codigo) =>
        Assert.True(KyLlmClient.Repetivel(null, codigo));

    [Fact]
    public void Esperas_do_retry_sao_2_4_e_8_segundos() =>
        Assert.Equal([2.0, 4.0, 8.0], KyLlmClient.EsperasDeRetry.Select(e => e.TotalSeconds));

    // ── max_tokens ──────────────────────────────────────────────────────────

    [Fact]
    public void Max_tokens_ausente_continua_ausente() =>
        Assert.Null(KyLlmClient.NormalizarMaxTokens(null));

    [Theory]
    [InlineData(100, 2000)]
    [InlineData(1999, 2000)]
    [InlineData(2000, 2000)]
    [InlineData(4000, 4000)]
    public void Max_tokens_informado_nunca_fica_abaixo_de_2000(int pedido, int esperado) =>
        Assert.Equal(esperado, KyLlmClient.NormalizarMaxTokens(pedido));

    // ── Códigos de erro ─────────────────────────────────────────────────────

    [Fact]
    public void Codigo_vem_do_corpo_quando_existe() =>
        Assert.Equal("creditos_esgotados", KyLlmClient.CodigoDeErro(
            """{"error":{"message":"sem saldo","type":"billing","code":"creditos_esgotados"}}""", 402));

    [Theory]
    [InlineData(401, "chave_invalida")]
    [InlineData(402, "creditos_esgotados")]
    [InlineData(404, "rota_inexistente")]
    [InlineData(429, "limite_gateway")]
    [InlineData(500, "provedor_indisponivel")]
    [InlineData(418, "erro_desconhecido")]
    public void Corpo_sem_codigo_cai_no_mapa_por_status(int status, string esperado) =>
        Assert.Equal(esperado, KyLlmClient.CodigoDeErro("<html>oops</html>", status));

    // ── Leitura da resposta ─────────────────────────────────────────────────

    [Fact]
    public void Resposta_padrao_openai_e_lida_com_uso()
    {
        var r = KyLlmClient.LerResposta("""
            {"object":"chat.completion","model":"kyllm-rapido",
             "choices":[{"index":0,"message":{"role":"assistant","content":"{\"headline\":\"ok\"}"},"finish_reason":"stop"}],
             "usage":{"prompt_tokens":1812,"completion_tokens":655,"total_tokens":2467}}
            """);

        Assert.True(r.Ok);
        Assert.NotNull(r.Json);
        Assert.Equal("ok", r.Json!.RootElement.GetProperty("headline").GetString());
        Assert.Equal(1812, r.PromptTokens);
        Assert.Equal(655, r.CompletionTokens);
    }

    [Fact]
    public void Cerca_de_markdown_e_removida_antes_do_parse()
    {
        var json = KyLlmClient.TentarJson("```json\n{\"a\":1}\n```");
        Assert.NotNull(json);
        Assert.Equal(1, json!.RootElement.GetProperty("a").GetInt32());
    }

    [Fact]
    public void Texto_que_nao_e_json_devolve_nulo() =>
        Assert.Null(KyLlmClient.TentarJson("desculpe, não consegui responder"));

    [Fact]
    public void Finish_reason_length_sem_conteudo_marca_para_repetir_com_o_dobro()
    {
        var r = KyLlmClient.LerResposta("""
            {"choices":[{"message":{"content":""},"finish_reason":"length"}],"usage":{"prompt_tokens":10,"completion_tokens":0}}
            """);

        Assert.True(r.Ok);
        Assert.True(r.CortadoSemConteudo);
        Assert.Null(r.Json);
    }

    [Fact]
    public void Sem_choices_e_resposta_vazia()
    {
        var r = KyLlmClient.LerResposta("""{"object":"chat.completion","choices":[]}""");
        Assert.False(r.Ok);
        Assert.Equal("resposta_vazia", r.ErrorCode);
    }

    [Fact]
    public void Corpo_nao_json_vira_json_invalido()
    {
        var r = KyLlmClient.LerResposta("<html>502</html>");
        Assert.False(r.Ok);
        Assert.Equal("json_invalido", r.ErrorCode);
    }

    // ── Chave de teste e toggles ────────────────────────────────────────────

    [Theory]
    [InlineData("kyllm_test_demo", true)]
    [InlineData("kyllm_live_abc", false)]
    [InlineData(null, false)]
    public void Prefixo_identifica_a_chave_de_teste(string? chave, bool esperado) =>
        Assert.Equal(esperado, new KyLlmSecrets { ApiKey = chave }.EhChaveDeTeste);

    [Fact]
    public void Resposta_fixa_da_chave_de_teste_e_json_valido()
    {
        using var json = KyLlmClient.RespostaDeTeste(AiUseCase.Test);
        Assert.True(json.RootElement.GetProperty("chaveDeTeste").GetBoolean());
        Assert.True(json.RootElement.GetProperty("ok").GetBoolean());
    }

    [Fact]
    public void Toggle_por_uso_respeita_a_configuracao()
    {
        var usos = new KyLlmUsos { Radar = false, Orcamento = true, Plano = false };

        Assert.False(KyLlmClient.UsoLigado(usos, AiUseCase.Radar));
        Assert.False(KyLlmClient.UsoLigado(usos, AiUseCase.RadarRegenerate));
        Assert.True(KyLlmClient.UsoLigado(usos, AiUseCase.QuoteSuggest));
        Assert.False(KyLlmClient.UsoLigado(usos, AiUseCase.MaintenanceSchedule));
        // O teste da integração nunca é bloqueado por toggle: é o botão de diagnóstico.
        Assert.True(KyLlmClient.UsoLigado(usos, AiUseCase.Test));
    }

    [Fact]
    public void Modelo_padrao_vem_da_configuracao_e_pode_ser_sobreposto()
    {
        var cfg = new KyLlmConfig { ModeloPadrao = "kyllm-rapido", ModeloAvancado = "kyllm-avancado" };

        Assert.Equal("kyllm-rapido", KyLlmClient.Modelo(cfg, new KyLlmOptions()));
        Assert.Equal("kyllm-avancado", KyLlmClient.Modelo(cfg, new KyLlmOptions(Model: "kyllm-avancado")));
    }

    [Fact]
    public void Base_url_padrao_entra_quando_o_campo_esta_vazio()
    {
        Assert.Equal(KyLlmConfig.BaseUrlPadrao, new KyLlmConfig { BaseUrl = null }.BaseUrlEfetiva);
        Assert.Equal(KyLlmConfig.BaseUrlPadrao, new KyLlmConfig { BaseUrl = "   " }.BaseUrlEfetiva);
        Assert.Equal("https://meu.gateway/v1", new KyLlmConfig { BaseUrl = "https://meu.gateway/v1" }.BaseUrlEfetiva);
    }

    [Fact]
    public void Teto_diario_libera_na_meia_noite_de_brasilia()
    {
        // 03:00 UTC de 7/dez = 00:00 de 7/dez em Brasília (UTC-3) → libera à meia-noite de 8/dez.
        var liberaEm = KyLlmClient.ProximaMeiaNoiteDeBrasilia(new DateTime(2026, 12, 7, 3, 0, 0, DateTimeKind.Utc));

        Assert.True(liberaEm > new DateTime(2026, 12, 7, 3, 0, 0, DateTimeKind.Utc));
        Assert.True(liberaEm <= new DateTime(2026, 12, 8, 4, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public void Toda_falha_de_ia_tem_mensagem_em_portugues()
    {
        foreach (var codigo in new[] { "creditos_esgotados", "chave_invalida", "rota_inexistente", "teto_diario",
                                       "limite_gateway", "timeout", "rede", "uso_desligado", "json_invalido", "xpto" })
        {
            var mensagem = IntegrationTester.MensagemDeErroDeIa(codigo);
            Assert.False(string.IsNullOrWhiteSpace(mensagem));
            Assert.EndsWith(".", mensagem);
        }
    }

    [Fact]
    public void Resultado_indisponivel_sempre_pede_fallback()
    {
        var r = KyLlmResult.Indisponivel("creditos_esgotados", 120);

        Assert.False(r.Ok);
        Assert.True(r.Fallback);
        Assert.Equal("creditos_esgotados", r.ErrorCode);
    }
}
