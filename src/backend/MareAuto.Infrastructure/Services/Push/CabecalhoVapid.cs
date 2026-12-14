using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MareAuto.Infrastructure.Services.Security;

namespace MareAuto.Infrastructure.Services.Push;

/// <summary>
/// O cabeçalho <c>Authorization</c> do Web Push (VAPID, RFC 8292): um JWT ES256 que prova ao serviço
/// de push quem está mandando. Sem ele o FCM responde <c>401</c> e nada sai.
///
/// <para>
/// <b>Por que não o <c>JwtSecurityTokenHandler</c>, que já está no projeto.</b> O VAPID não é um JWT
/// comum: a assinatura tem de ser o par <c>r‖s</c> cru de 64 bytes (P1363), e o handler da Microsoft
/// trata a curva pela ponte do <c>SecurityKey</c>, em que a mesma chave vira DER em algumas
/// configurações — o sintoma é um <c>401</c> do serviço de push sem nenhuma pista. Montar as três
/// partes à mão são seis linhas e tira a dúvida: <c>SignData</c> com
/// <c>IeeeP1363FixedFieldConcatenation</c> é exatamente o que a RFC pede.
/// </para>
/// </summary>
public static class CabecalhoVapid
{
    /// <summary>
    /// Validade do token. A RFC 8292 permite até 24 h; 12 h deixa margem para relógio adiantado no
    /// servidor sem precisar de token novo a cada push.
    /// </summary>
    public static readonly TimeSpan Validade = TimeSpan.FromHours(12);

    /// <summary>
    /// A audiência do JWT é a ORIGEM do endpoint (esquema + host), nunca a URL inteira: o serviço de
    /// push compara com a própria origem e recusa o token que traga o caminho junto.
    /// Pura, para o teste cobrir cada serviço (FCM, Mozilla, WNS) sem assinar nada.
    /// </summary>
    public static string Audiencia(string endpoint)
    {
        var url = new Uri(endpoint);
        return $"{url.Scheme}://{url.Authority}";
    }

    /// <summary>
    /// Valor pronto do <c>Authorization</c>: <c>vapid t=&lt;jwt&gt;, k=&lt;chave pública&gt;</c>.
    /// </summary>
    public static string Montar(string endpoint, ConfiguracaoDoWebPush cfg, DateTimeOffset agora)
    {
        var jwt = Jwt(Audiencia(endpoint), cfg.Subject, cfg.Par(), agora);
        return $"vapid t={jwt}, k={cfg.ChavePublica}";
    }

    /// <summary>O JWT ES256 em si. Público para o teste conferir a assinatura com a chave pública.</summary>
    public static string Jwt(string audiencia, string subject, ECParameters par, DateTimeOffset agora)
    {
        var cabecalho = Base64Url.Encode("""{"typ":"JWT","alg":"ES256"}"""u8);

        // `JsonSerializer` com um anônimo resolveria, mas a ORDEM e a ausência de espaços passam a
        // depender do serializador: um JWT é bytes assinados, e o que se assina tem de ser o que se
        // envia. Escrito à mão, o que se lê é o que vai.
        var payload = Base64Url.Encode(Encoding.UTF8.GetBytes(
            $"{{\"aud\":{JsonSerializer.Serialize(audiencia)},\"exp\":{agora.Add(Validade).ToUnixTimeSeconds()},\"sub\":{JsonSerializer.Serialize(subject)}}}"));

        var assinado = Encoding.ASCII.GetBytes($"{cabecalho}.{payload}");
        using var ecdsa = ECDsa.Create(par);
        var assinatura = ecdsa.SignData(assinado, HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation);

        return $"{cabecalho}.{payload}.{Base64Url.Encode(assinatura)}";
    }
}
