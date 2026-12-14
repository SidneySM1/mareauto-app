using System.Security.Cryptography;
using MareAuto.API.Endpoints.Mensagens;
using MareAuto.Infrastructure.Services.Security;

namespace MareAuto.Tests.Mensagens;

/// <summary>
/// A validação da inscrição de push. Conferir aqui, na entrada, é o que impede que uma chave torta
/// vire um push que o serviço aceita e o aparelho nunca mostra — defeito que só apareceria no log do
/// worker, dias depois.
/// </summary>
public sealed class PushEndpointsTests
{
    private const string EndpointValido = "https://fcm.googleapis.com/fcm/send/cQc1:APA91bH";

    private static string ChaveValida()
    {
        using var ecdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var q = ecdh.ExportParameters(false).Q;
        var bytes = new byte[65];
        bytes[0] = 0x04;
        q.X!.CopyTo(bytes, 1);
        q.Y!.CopyTo(bytes, 33);
        return Base64Url.Encode(bytes);
    }

    private static string AuthValido() => Base64Url.Encode(RandomNumberGenerator.GetBytes(16));

    [Fact]
    public void Inscricao_bem_formada_passa()
    {
        Assert.Null(PushEndpoints.Validar(new InscreverPushRequest(EndpointValido, ChaveValida(), AuthValido())));
    }

    [Fact]
    public void Endpoint_vazio_e_recusado()
    {
        Assert.NotNull(PushEndpoints.Validar(new InscreverPushRequest("", ChaveValida(), AuthValido())));
    }

    [Theory]
    [InlineData("http://fcm.googleapis.com/fcm/send/x")] // sem TLS: push não existe fora de https
    [InlineData("/fcm/send/x")]                           // relativo
    [InlineData("nao-e-url")]
    public void Endpoint_que_nao_e_url_https_e_recusado(string endpoint)
    {
        Assert.NotNull(PushEndpoints.Validar(new InscreverPushRequest(endpoint, ChaveValida(), AuthValido())));
    }

    [Fact]
    public void Endpoint_mais_longo_que_a_coluna_e_recusado()
    {
        // Sem esta conferência o INSERT estouraria com erro de banco em vez de uma mensagem legível.
        var comprido = "https://fcm.googleapis.com/fcm/send/" + new string('a', 500);

        Assert.NotNull(PushEndpoints.Validar(new InscreverPushRequest(comprido, ChaveValida(), AuthValido())));
    }

    [Fact]
    public void Chave_p256dh_com_tamanho_errado_e_recusada()
    {
        var curta = Base64Url.Encode(RandomNumberGenerator.GetBytes(32));

        Assert.Contains("p256dh", PushEndpoints.Validar(new InscreverPushRequest(EndpointValido, curta, AuthValido()))!);
    }

    [Fact]
    public void Chave_p256dh_que_nao_e_base64url_e_recusada()
    {
        Assert.Contains("p256dh", PushEndpoints.Validar(new InscreverPushRequest(EndpointValido, "não é base64!", AuthValido()))!);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(32)]
    public void Segredo_de_autenticacao_fora_dos_16_bytes_e_recusado(int tamanho)
    {
        var auth = Base64Url.Encode(RandomNumberGenerator.GetBytes(tamanho));

        Assert.NotNull(PushEndpoints.Validar(new InscreverPushRequest(EndpointValido, ChaveValida(), auth)));
    }
}
