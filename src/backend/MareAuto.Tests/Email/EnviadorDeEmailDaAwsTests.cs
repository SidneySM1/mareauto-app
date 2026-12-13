using System.Net;
using System.Text;
using System.Text.Json;
using MareAuto.Infrastructure.Services.Aws;
using MareAuto.Infrastructure.Services.Email;
using MareAuto.Tests.Veiculos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Email;

/// <summary>
/// O envio pelo SES (API v2, <c>POST /v2/email/outbound-emails</c>), assinado à mão.
///
/// <para>
/// O que estes testes protegem é a PROMESSA da tela: quem clica em "esqueci minha senha" ou convida
/// alguém recebe e-mail. E protegem o contrário também — que nenhuma falha do SES vire exceção, já
/// que esse envio acontece dentro da requisição do usuário.
/// </para>
/// </summary>
public class EnviadorDeEmailDaAwsTests
{
    private const string Secret = "wJalrXUtnFEMI/K7MDENG+bPxRfiCYEXAMPLEKEY";

    [Fact]
    public async Task Sem_credencial_nem_remetente_nao_envia_e_diz_o_que_falta()
    {
        var (enviador, handler) = Montar(new Dictionary<string, string?>());

        Assert.False(enviador.Configurado);

        var r = await enviador.EnviarAsync("fulano@exemplo.com", "Assunto", "<p>oi</p>", "oi", default);

        Assert.False(r.Enviado);
        Assert.Empty(handler.Chamadas);                                   // nem tentou falar com a AWS
        Assert.Contains(ConfiguracaoDaAws.ChaveAccessKey, r.Erro);        // o log diz QUAL variável falta
    }

    [Fact]
    public void Com_credencial_e_sem_remetente_o_motivo_aponta_o_remetente()
    {
        var (enviador, _) = Montar(new Dictionary<string, string?>
        {
            [ConfiguracaoDaAws.ChaveAccessKey] = "AKIDEXAMPLE",
            [ConfiguracaoDaAws.ChaveSecretKey] = Secret,
        });

        Assert.False(enviador.Configurado);
        Assert.Contains(ConfiguracaoDaAws.ChaveSesFrom, enviador.MotivoDeNaoConfigurado);
    }

    [Fact]
    public async Task Envia_para_o_endpoint_do_ses_da_regiao_assinado_como_ses()
    {
        var (enviador, handler) = Montar(Completa());

        var r = await enviador.EnviarAsync("fulano@exemplo.com", "Redefinir sua senha", "<p>link</p>", "link", default);

        Assert.True(r.Enviado);
        Assert.Equal("0100018e-mensagem", r.IdNoProvedor);

        var pedido = handler.Pedidos.Single();
        Assert.Equal(HttpMethod.Post, pedido.Method);
        Assert.Equal("https://email.sa-east-1.amazonaws.com/v2/email/outbound-emails", pedido.RequestUri!.ToString());

        var auth = pedido.Headers.GetValues("Authorization").Single();
        Assert.Contains("/sa-east-1/ses/aws4_request", auth);
        // O SHA-256 assinado tem de ser o DO CORPO: assinar corpo vazio num POST com corpo é o
        // erro clássico aqui, e a AWS devolve 403 sem dizer qual parte não fecha.
        Assert.Equal(AssinaturaSigV4.Sha256Hex(Encoding.UTF8.GetBytes(handler.Corpos.Single())),
            pedido.Headers.GetValues("x-amz-content-sha256").Single());
    }

    [Fact]
    public async Task O_corpo_segue_o_formato_da_api_v2_com_html_texto_e_utf8()
    {
        var (enviador, handler) = Montar(Completa());

        await enviador.EnviarAsync("fulano@exemplo.com", "Convite", "<p>Olá</p>", "Olá", default);

        using var json = JsonDocument.Parse(handler.Corpos.Single());
        var raiz = json.RootElement;

        Assert.Equal("fulano@exemplo.com", raiz.GetProperty("Destination").GetProperty("ToAddresses")[0].GetString());
        var simples = raiz.GetProperty("Content").GetProperty("Simple");
        Assert.Equal("Convite", simples.GetProperty("Subject").GetProperty("Data").GetString());
        Assert.Equal("UTF-8", simples.GetProperty("Subject").GetProperty("Charset").GetString());
        Assert.Equal("<p>Olá</p>", simples.GetProperty("Body").GetProperty("Html").GetProperty("Data").GetString());
        Assert.Equal("Olá", simples.GetProperty("Body").GetProperty("Text").GetProperty("Data").GetString());
    }

    [Fact]
    public async Task O_remetente_com_acento_vai_codificado_no_cabecalho()
    {
        var chaves = Completa();
        chaves[ConfiguracaoDaAws.ChaveSesFrom] = "Maré Auto <nao-responda@mareauto.com.br>";
        var (enviador, handler) = Montar(chaves);

        await enviador.EnviarAsync("fulano@exemplo.com", "Convite", "<p>oi</p>", "oi", default);

        using var json = JsonDocument.Parse(handler.Corpos.Single());
        Assert.Equal("=?UTF-8?B?TWFyw6kgQXV0bw==?= <nao-responda@mareauto.com.br>",
            json.RootElement.GetProperty("FromEmailAddress").GetString());
    }

    [Fact]
    public void Remetente_sem_acento_e_sem_nome_passa_inteiro()
    {
        Assert.Equal("Mare Auto <x@y.com>", EnviadorDeEmailDaAws.Remetente("Mare Auto <x@y.com>"));
        Assert.Equal("x@y.com", EnviadorDeEmailDaAws.Remetente(" x@y.com "));
    }

    [Fact]
    public async Task Ses_que_recusa_volta_como_falha_e_nao_como_excecao()
    {
        var (enviador, _) = Montar(Completa(), req => new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent(
                """{"message":"Email address is not verified. The following identities failed: x@y.com"}""",
                Encoding.UTF8, "application/json"),
        });

        var r = await enviador.EnviarAsync("fulano@exemplo.com", "Assunto", "<p>oi</p>", "oi", default);

        Assert.False(r.Enviado);
        Assert.Equal(400, r.StatusCode);
        // O que a AWS diz (identidade não verificada) mais o que fazer (verificar o domínio).
        Assert.Contains("not verified", r.Erro);
        Assert.Contains("domínio do remetente", r.Erro);
    }

    [Fact]
    public async Task Rede_caida_volta_como_falha_e_nao_derruba_quem_chamou()
    {
        var (enviador, _) = Montar(Completa(), _ => throw new HttpRequestException("sem rota para o host"));

        var r = await enviador.EnviarAsync("fulano@exemplo.com", "Assunto", "<p>oi</p>", "oi", default);

        Assert.False(r.Enviado);
        Assert.Contains("sem rota para o host", r.Erro);
    }

    [Fact]
    public async Task Destinatario_invalido_nao_vira_chamada_de_rede()
    {
        var (enviador, handler) = Montar(Completa());

        var r = await enviador.EnviarAsync("  ", "Assunto", "<p>oi</p>", "oi", default);

        Assert.False(r.Enviado);
        Assert.Empty(handler.Chamadas);
    }

    // ───────────────────────── apoio ─────────────────────────

    private static Dictionary<string, string?> Completa() => new()
    {
        [ConfiguracaoDaAws.ChaveAccessKey] = "AKIDEXAMPLE",
        [ConfiguracaoDaAws.ChaveSecretKey] = Secret,
        [ConfiguracaoDaAws.ChaveRegion] = "sa-east-1",
        [ConfiguracaoDaAws.ChaveSesFrom] = "nao-responda@mareauto.com.br",
    };

    private static (EnviadorDeEmailDaAws Enviador, HandlerFalso Handler) Montar(
        Dictionary<string, string?> chaves, Func<HttpRequestMessage, HttpResponseMessage>? responder = null)
    {
        var handler = new HandlerFalso(responder ?? (_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"MessageId":"0100018e-mensagem"}""", Encoding.UTF8, "application/json"),
        }));

        var config = new ConfiguracaoDaAws(new ConfigurationBuilder().AddInMemoryCollection(chaves).Build());
        return (new EnviadorDeEmailDaAws(new FabricaFalsa(handler), config, NullLogger<EnviadorDeEmailDaAws>.Instance), handler);
    }
}
