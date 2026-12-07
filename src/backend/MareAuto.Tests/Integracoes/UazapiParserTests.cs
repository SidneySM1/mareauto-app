using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Services.Uazapi;

namespace MareAuto.Tests.Integracoes;

/// <summary>
/// Parser tolerante da uazapi (INTEGRACOES §12): a uazapi não publica o envelope, então o cliente
/// varre a árvore. Três formatos de <c>/instance/status</c>, <c>group/list</c> envelopado e
/// extração do id de envio.
/// </summary>
public sealed class UazapiParserTests
{
    private static JsonDocument J(string json) => JsonDocument.Parse(json);

    // ── /instance/status ────────────────────────────────────────────────────

    [Fact]
    public void Estado_no_nivel_raso()
    {
        var r = UazapiClient.LerEstado(J("""{"status":"connected","owner":"5585999990000@s.whatsapp.net"}"""));
        Assert.Equal("connected", r.State);
        Assert.True(r.Connected);
        Assert.Equal("5585999990000", r.PairedNumber);
    }

    [Fact]
    public void Estado_aninhado_em_instance()
    {
        var r = UazapiClient.LerEstado(J("""{"instance":{"status":"disconnected","wid":"5511988887777@s.whatsapp.net"}}"""));
        Assert.Equal("disconnected", r.State);
        Assert.False(r.Connected);
        Assert.Equal("5511988887777", r.PairedNumber);
    }

    [Fact]
    public void Estado_em_state_dentro_de_array()
    {
        var r = UazapiClient.LerEstado(J("""{"data":[{"state":"hibernated","phone":"558533334444"}]}"""));
        Assert.Equal("hibernated", r.State);
        Assert.Equal("558533334444", r.PairedNumber);
    }

    [Fact]
    public void Estado_desconhecido_quando_nao_ha_nada_reconhecivel()
    {
        var r = UazapiClient.LerEstado(J("""{"foo":"bar"}"""));
        Assert.Equal("unknown", r.State);
        Assert.Null(r.PairedNumber);
    }

    [Fact]
    public void O_mais_raso_ganha_quando_ha_dois_estados()
    {
        // Varredura em largura: o campo do nível de cima é o oficial.
        var r = UazapiClient.LerEstado(J("""{"status":"connected","instance":{"status":"disconnected"}}"""));
        Assert.Equal("connected", r.State);
    }

    [Fact]
    public void Jid_de_grupo_nunca_vira_numero_pareado()
    {
        var r = UazapiClient.LerEstado(J("""{"status":"connected","jid":"120363000000000000@g.us"}"""));
        Assert.Equal("connected", r.State);
        Assert.Null(r.PairedNumber);
    }

    [Fact]
    public void Numero_pareado_com_arroba_s_whatsapp_net_em_qualquer_chave()
    {
        var r = UazapiClient.LerEstado(J("""{"connectionStatus":"connecting","me":{"id":"5585912345678@s.whatsapp.net"}}"""));
        Assert.Equal("connecting", r.State);
        Assert.Equal("5585912345678", r.PairedNumber);
    }

    /// <summary>
    /// O JID do WhatsApp é <c>usuario[:aparelho]@servidor</c>, e o sufixo depois dos dois-pontos é o
    /// id do DISPOSITIVO, não parte do telefone. Cortando só no <c>@</c>, o <c>:52</c> era colado no
    /// fim e a tela de Integrações mostrava, embaixo de "Sessão conectada", um número de 15 dígitos
    /// que o dono da oficina olhava e não reconhecia como o próprio.
    /// </summary>
    [Theory]
    [InlineData("5585994308471:52@s.whatsapp.net", "5585994308471")]
    [InlineData("5585994308471:1@s.whatsapp.net", "5585994308471")]
    [InlineData("5585994308471@s.whatsapp.net", "5585994308471")]
    [InlineData("558594308471:52@s.whatsapp.net", "558594308471")]   // formato antigo, sem o 9
    public void Sufixo_de_aparelho_no_jid_nao_entra_no_numero(string jid, string esperado)
    {
        var r = UazapiClient.LerEstado(J($$"""{"status":"connected","owner":"{{jid}}"}"""));
        Assert.Equal("connected", r.State);
        Assert.Equal(esperado, r.PairedNumber);
    }

    // ── /group/list ─────────────────────────────────────────────────────────

    [Fact]
    public void Grupos_em_array_na_raiz()
    {
        var grupos = UazapiClient.LerGrupos(J("""
            [{"JID":"120363111111111111@g.us","Name":"Equipe Oficina"},
             {"JID":"120363222222222222@g.us","Name":"Pátio"}]
            """));

        Assert.Equal(2, grupos.Count);
        Assert.Equal("120363111111111111@g.us", grupos[0].Jid);
        Assert.Equal("Equipe Oficina", grupos[0].Name);
        Assert.Equal("Pátio", grupos[1].Name);
    }

    [Fact]
    public void Grupos_envelopados_em_objeto()
    {
        var grupos = UazapiClient.LerGrupos(J("""
            {"ok":true,"groups":[{"id":"120363333333333333@g.us","subject":"Mecânicos"}]}
            """));

        Assert.Single(grupos);
        Assert.Equal("120363333333333333@g.us", grupos[0].Jid);
        Assert.Equal("Mecânicos", grupos[0].Name);
    }

    [Fact]
    public void Grupo_sem_nome_cai_no_numero_do_jid()
    {
        var grupos = UazapiClient.LerGrupos(J("""[{"JID":"120363444444444444@g.us"}]"""));
        Assert.Single(grupos);
        Assert.Equal("120363444444444444", grupos[0].Name);
    }

    [Fact]
    public void Jid_repetido_entra_uma_vez_so()
    {
        var grupos = UazapiClient.LerGrupos(J("""
            {"a":[{"JID":"120363555555555555@g.us","Name":"X"}],"b":[{"JID":"120363555555555555@g.us","Name":"X"}]}
            """));
        Assert.Single(grupos);
    }

    [Fact]
    public void Contato_individual_nao_entra_na_lista_de_grupos()
    {
        var grupos = UazapiClient.LerGrupos(J("""[{"JID":"5585999990000@s.whatsapp.net","Name":"Sidney"}]"""));
        Assert.Empty(grupos);
    }

    // ── /send/text ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData("""{"id":"3EB0ABC","status":"PENDING"}""", "3EB0ABC")]
    [InlineData("""{"messageid":"ABC123"}""", "ABC123")]
    [InlineData("""{"key":{"id":"XYZ789"}}""", "XYZ789")]
    [InlineData("""{"result":{"messageId":"MID1"}}""", "MID1")]
    public void Id_da_mensagem_em_qualquer_das_formas(string json, string esperado)
    {
        var r = UazapiClient.LerEnvio(J(json));
        Assert.Equal(esperado, r.MessageId);
    }

    [Fact]
    public void Resposta_vazia_nao_quebra_o_envio()
    {
        var r = UazapiClient.LerEnvio(null);
        Assert.Null(r.MessageId);
        Assert.Equal(200, r.HttpStatus);
    }

    // ── Destino ─────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("85999990000", "5585999990000")]          // celular nacional ganha 55
    [InlineData("(85) 99999-0000", "5585999990000")]       // máscara
    [InlineData("5585999990000", "5585999990000")]         // já normalizado
    [InlineData("8533334444", "558533334444")]             // fixo
    [InlineData("5585999990000@s.whatsapp.net", "5585999990000")]  // JID individual vira dígitos
    public void Numero_normaliza_para_e164_sem_mais(string entrada, string esperado) =>
        Assert.Equal(esperado, UazapiClient.NormalizarDestino(entrada));

    [Fact]
    public void Jid_de_grupo_passa_inteiro()
    {
        const string jid = "120363111111111111@g.us";
        Assert.Equal(jid, UazapiClient.NormalizarDestino(jid));
    }

    [Theory]
    [InlineData("20999990000")]   // DDD 20 não existe
    [InlineData("85899990000")]   // celular de 11 dígitos sem o 9
    [InlineData("1234")]
    [InlineData("")]
    public void Numero_invalido_vira_erro_que_nao_se_repete(string entrada)
    {
        var ex = Assert.Throws<UazapiException>(() => UazapiClient.NormalizarDestino(entrada));
        Assert.False(ex.Retryable);
        Assert.Equal(400, ex.StatusCode);
    }

    [Theory]
    [InlineData("image", "image")]
    [InlineData("video", "video")]
    [InlineData("audio", "audio")]
    [InlineData("pdf", "document")]
    [InlineData(null, "document")]
    public void Tipo_de_midia_mapeia_para_o_que_a_uazapi_aceita(string? entrada, string esperado) =>
        Assert.Equal(esperado, UazapiClient.TipoDeMidia(entrada));
}
