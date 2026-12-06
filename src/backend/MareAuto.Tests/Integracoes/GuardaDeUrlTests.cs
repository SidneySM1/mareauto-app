using System.Net;
using MareAuto.Infrastructure.Services.Integrations;

namespace MareAuto.Tests.Integracoes;

/// <summary>
/// Bloqueio de URL privada (INTEGRACOES §0 e §12; NF-05). Sem isso a tela de integrações viraria
/// um proxy para a rede interna do servidor (SSRF).
/// </summary>
public sealed class GuardaDeUrlTests
{
    [Theory]
    [InlineData("https://minha.uazapi.com")]
    [InlineData("https://api.exemplo.com.br/instancia")]
    [InlineData("https://sub.dominio.io:8443/base")]
    public void Url_publica_https_passa(string url) =>
        Assert.True(GuardaDeUrl.Validar(url).Ok);

    [Theory]
    [InlineData("http://minha.uazapi.com")]
    [InlineData("ftp://servidor.com")]
    [InlineData("minha.uazapi.com")]
    public void Sem_https_e_recusada_com_url_invalida(string url)
    {
        var v = GuardaDeUrl.Validar(url);
        Assert.False(v.Ok);
        Assert.Equal(GuardaDeUrl.CodigoUrlInvalida, v.Codigo);
    }

    [Theory]
    [InlineData("https://localhost/api")]
    [InlineData("https://127.0.0.1/api")]
    [InlineData("https://10.0.0.5/api")]
    [InlineData("https://172.16.3.9/api")]
    [InlineData("https://192.168.0.1/api")]
    [InlineData("https://169.254.169.254/latest/meta-data")]   // metadados da nuvem
    [InlineData("https://100.64.0.1/api")]                     // CGNAT
    [InlineData("https://[::1]/api")]
    public void Rede_interna_e_bloqueada(string url)
    {
        var v = GuardaDeUrl.Validar(url);
        Assert.False(v.Ok);
        Assert.Equal(GuardaDeUrl.CodigoUrlBloqueada, v.Codigo);
    }

    [Fact]
    public void Url_vazia_pede_o_preenchimento()
    {
        var v = GuardaDeUrl.Validar("  ");
        Assert.False(v.Ok);
        Assert.Equal(GuardaDeUrl.CodigoUrlInvalida, v.Codigo);
        Assert.Contains("Informe", v.Mensagem);
    }

    [Theory]
    [InlineData("10.1.2.3", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("169.254.1.1", true)]
    [InlineData("172.31.255.255", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("192.168.255.1", true)]
    [InlineData("8.8.8.8", false)]
    [InlineData("200.147.3.157", false)]
    [InlineData("224.0.0.1", true)]
    [InlineData("fc00::1", true)]
    [InlineData("2001:4860:4860::8888", false)]
    public void Classificacao_de_ip(string ip, bool privado) =>
        Assert.Equal(privado, GuardaDeUrl.EhPrivado(IPAddress.Parse(ip)));

    [Fact]
    public async Task Dns_que_nao_resolve_nao_bloqueia()
    {
        // Pode ser só a rede do servidor: o teste da integração é que vai dizer se funciona.
        var v = await GuardaDeUrl.ValidarComDnsAsync("https://nao-existe-mare-auto-" + Guid.NewGuid().ToString("N") + ".com", default);
        Assert.True(v.Ok);
    }

    [Fact]
    public async Task Localhost_e_bloqueado_mesmo_na_checagem_com_dns()
    {
        var v = await GuardaDeUrl.ValidarComDnsAsync("https://localhost:9000", default);
        Assert.False(v.Ok);
        Assert.Equal(GuardaDeUrl.CodigoUrlBloqueada, v.Codigo);
    }
}
