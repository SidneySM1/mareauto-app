using System.Net;
using System.Net.Sockets;

namespace MareAuto.Infrastructure.Services.Integrations;

/// <summary>
/// Validação de URL informada pelo usuário (INTEGRACOES §0 e §11; NF-05): <c>https://</c>
/// obrigatório e resolução DNS recusando loopback, rede privada, link-local, CGNAT e
/// multicast — senão o servidor viraria um proxy para a rede interna (SSRF).
/// O <c>HttpClient</c> dos provedores vai com <c>AllowAutoRedirect=false</c> pelo mesmo motivo.
/// </summary>
public static class GuardaDeUrl
{
    public enum Situacao { Ok, NaoEhHttps, FormatoInvalido, Bloqueada }

    public sealed record Veredito(Situacao Situacao, string? Mensagem, string? Codigo)
    {
        public bool Ok => Situacao == Situacao.Ok;

        public static readonly Veredito Valida = new(Situacao.Ok, null, null);
    }

    public const string CodigoUrlInvalida = "url_invalida";
    public const string CodigoUrlBloqueada = "url_bloqueada";

    /// <summary>Checagem sintática (sem DNS): serve para validar no <c>PUT</c> sem esperar a rede.</summary>
    public static Veredito Validar(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return new Veredito(Situacao.FormatoInvalido, "Informe a URL do servidor.", CodigoUrlInvalida);

        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
            return new Veredito(Situacao.FormatoInvalido, "URL inválida. Use o endereço completo, por exemplo https://minha.uazapi.com", CodigoUrlInvalida);

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            return new Veredito(Situacao.NaoEhHttps, "A URL do servidor precisa começar com https://", CodigoUrlInvalida);

        // IP literal já dá veredito sem DNS.
        if (IPAddress.TryParse(uri.DnsSafeHost, out var ip) && EhPrivado(ip))
            return Bloqueada();

        if (uri.IsLoopback || uri.DnsSafeHost.Equals("localhost", StringComparison.OrdinalIgnoreCase))
            return Bloqueada();

        return Veredito.Valida;
    }

    /// <summary>Checagem completa: sintaxe + DNS. Falha de DNS NÃO bloqueia (pode ser rede do servidor).</summary>
    public static async Task<Veredito> ValidarComDnsAsync(string? url, CancellationToken ct)
    {
        var sintaxe = Validar(url);
        if (!sintaxe.Ok) return sintaxe;

        var host = new Uri(url!.Trim()).DnsSafeHost;
        if (IPAddress.TryParse(host, out _)) return Veredito.Valida;

        try
        {
            var ips = await Dns.GetHostAddressesAsync(host, ct);
            if (ips.Length > 0 && ips.All(EhPrivado)) return Bloqueada();
            if (ips.Any(EhPrivado)) return Bloqueada();
        }
        catch (SocketException) { /* host não resolve aqui: o teste da integração dirá. */ }
        catch (OperationCanceledException) { throw; }

        return Veredito.Valida;
    }

    private static Veredito Bloqueada() =>
        new(Situacao.Bloqueada,
            "Esse endereço aponta para a própria rede do servidor e foi bloqueado. Use o endereço público da sua instância.",
            CodigoUrlBloqueada);

    /// <summary>Loopback, privado (10/8, 172.16/12, 192.168/16), link-local, CGNAT (100.64/10), multicast, ::1, fc00::/7.</summary>
    public static bool EhPrivado(IPAddress ip)
    {
        if (IPAddress.IsLoopback(ip)) return true;

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = ip.GetAddressBytes();
            return b[0] switch
            {
                0 or 10 or 127 => true,
                100 => b[1] >= 64 && b[1] <= 127,            // CGNAT
                169 => b[1] == 254,                           // link-local
                172 => b[1] >= 16 && b[1] <= 31,
                192 => (b[1] == 168) || (b[1] == 0 && b[2] == 0),
                198 => b[1] is 18 or 19,                      // benchmarking
                >= 224 => true,                               // multicast e reservado
                _ => false,
            };
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast) return true;
            if (ip.IsIPv4MappedToIPv6) return EhPrivado(ip.MapToIPv4());
            var b = ip.GetAddressBytes();
            return (b[0] & 0xFE) == 0xFC;                     // fc00::/7 (unique local)
        }

        return true;
    }
}
