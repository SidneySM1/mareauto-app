using MareAuto.Infrastructure.Services.Aws;

namespace MareAuto.Tests.Email;

/// <summary>
/// A assinatura SigV4 feita à mão, agora compartilhada por S3 e SES.
///
/// <para>
/// <b>Por que isto merece teste.</b> Assinatura errada não dá erro de compilação: dá
/// <c>403 SignatureDoesNotMatch</c> em produção, no envio de um e-mail de recuperação de senha, com
/// mensagem que não diz qual pedaço está errado. O valor conhecido abaixo (o da documentação da AWS)
/// é o que amarra a derivação da chave — se alguém trocar a ordem dos quatro HMACs, este teste cai
/// antes de o SES cair.
/// </para>
/// </summary>
public class AssinaturaSigV4Tests
{
    // Exemplo publicado pela AWS ("deriving a signing key"): secret de exemplo, 20120215,
    // us-east-1, iam. É um vetor externo, não um valor que saiu desta implementação.
    private const string SecretDoExemplo = "wJalrXUtnFEMI/K7MDENG+bPxRfiCYEXAMPLEKEY";
    private const string ChaveEsperada = "f4780e2d9f65fa895f9c67b32ce1baf0b0d8a43505a000a1a9e090d414db404d";

    [Fact]
    public void A_chave_derivada_bate_com_o_exemplo_publicado_pela_aws()
    {
        var chave = AssinaturaSigV4.ChaveDeAssinatura(SecretDoExemplo, "20120215", "us-east-1", "iam");

        Assert.Equal(ChaveEsperada, AssinaturaSigV4.Hex(chave));
    }

    [Fact]
    public void O_sha256_do_corpo_vazio_e_a_constante_que_o_s3_usa()
    {
        Assert.Equal(AssinaturaSigV4.CorpoVazioSha256, AssinaturaSigV4.Sha256Hex([]));
    }

    [Fact]
    public void Assinar_poe_os_tres_cabecalhos_e_o_escopo_do_servico_pedido()
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://email.sa-east-1.amazonaws.com/v2/email/outbound-emails");

        AssinaturaSigV4.AssinarComCabecalho(req, AssinaturaSigV4.CorpoVazioSha256, "ses", "sa-east-1",
            "AKIDEXAMPLE", SecretDoExemplo, new DateTime(2026, 12, 13, 10, 30, 0, DateTimeKind.Utc));

        Assert.Equal("20261213T103000Z", req.Headers.GetValues("x-amz-date").Single());
        Assert.Equal(AssinaturaSigV4.CorpoVazioSha256, req.Headers.GetValues("x-amz-content-sha256").Single());
        Assert.Equal("email.sa-east-1.amazonaws.com", req.Headers.Host);

        var auth = req.Headers.GetValues("Authorization").Single();
        Assert.StartsWith("AWS4-HMAC-SHA256 Credential=AKIDEXAMPLE/20261213/sa-east-1/ses/aws4_request", auth);
        Assert.Contains("SignedHeaders=host;x-amz-content-sha256;x-amz-date", auth);
    }

    [Fact]
    public void O_mesmo_pedido_em_servicos_diferentes_assina_diferente()
    {
        // É o ponto de ter `servico` como parâmetro: uma assinatura de S3 não serve para o SES,
        // e trocar isso por uma constante só apareceria como 403 em produção.
        var instante = new DateTime(2026, 12, 13, 10, 30, 0, DateTimeKind.Utc);

        Assert.NotEqual(Assinatura("s3", instante), Assinatura("ses", instante));
        Assert.Equal(Assinatura("ses", instante), Assinatura("ses", instante));
    }

    [Fact]
    public void Regiao_diferente_assina_diferente()
    {
        var instante = new DateTime(2026, 12, 13, 10, 30, 0, DateTimeKind.Utc);

        using var sp = new HttpRequestMessage(HttpMethod.Post, "https://email.sa-east-1.amazonaws.com/v2/email/outbound-emails");
        using var va = new HttpRequestMessage(HttpMethod.Post, "https://email.sa-east-1.amazonaws.com/v2/email/outbound-emails");

        AssinaturaSigV4.AssinarComCabecalho(sp, AssinaturaSigV4.CorpoVazioSha256, "ses", "sa-east-1", "AKIDEXAMPLE", SecretDoExemplo, instante);
        AssinaturaSigV4.AssinarComCabecalho(va, AssinaturaSigV4.CorpoVazioSha256, "ses", "us-east-1", "AKIDEXAMPLE", SecretDoExemplo, instante);

        Assert.NotEqual(sp.Headers.GetValues("Authorization").Single(), va.Headers.GetValues("Authorization").Single());
    }

    [Fact]
    public void O_caminho_canonico_preserva_a_barra_entre_segmentos()
    {
        // A barra NÃO é escapada (seria %2F e a AWS recusaria), mas cada segmento é codificado
        // individualmente — é o que faz uma chave com caractere especial continuar assinável.
        var uri = new Uri("https://s3.sa-east-1.amazonaws.com/balde/tenant/2026/foto.jpg");

        Assert.Equal("/balde/tenant/2026/foto.jpg", AssinaturaSigV4.CaminhoCanonico(uri));
        Assert.Equal("/v2/email/outbound-emails",
            AssinaturaSigV4.CaminhoCanonico(new Uri("https://email.sa-east-1.amazonaws.com/v2/email/outbound-emails")));
    }

    private static string Assinatura(string servico, DateTime instante)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://exemplo.sa-east-1.amazonaws.com/v2/email/outbound-emails");
        AssinaturaSigV4.AssinarComCabecalho(req, AssinaturaSigV4.CorpoVazioSha256, servico, "sa-east-1",
            "AKIDEXAMPLE", SecretDoExemplo, instante);
        return req.Headers.GetValues("Authorization").Single();
    }
}
