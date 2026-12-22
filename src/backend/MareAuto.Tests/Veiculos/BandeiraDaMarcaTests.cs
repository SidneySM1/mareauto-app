using System.Net;
using System.Text;
using MareAuto.Infrastructure.Services.Vehicles.Logos;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Veiculos;

/// <summary>
/// Cadeia da bandeira da marca (INTEGRACOES §6; APIS-EXTERNAS §4): SimpleIcons → Wikimedia mapeado →
/// SVG de iniciais. O que importa testar é que ela NUNCA falha e que não gasta chamada de rede com
/// slug inexistente (os 404 do SimpleIcons estão medidos no doc).
/// </summary>
public sealed class BandeiraDaMarcaTests
{
    private static BrandLogoProvider Provedor(HandlerFalso handler, ArmazenamentoFalso disco) =>
        new(new FabricaFalsa(handler), disco, NullLogger<BrandLogoProvider>.Instance);

    [Theory]
    [InlineData("Honda", "honda")]
    [InlineData("VW - VolksWagen", "volkswagen")]
    [InlineData("GM - Chevrolet", "chevrolet")]
    [InlineData("Citroën", "citroen")]
    [InlineData("Kia Motors", "kia")]
    [InlineData("Aston Martin", "astonmartin")]
    public void Marca_da_fipe_vira_slug_do_simpleicons(string marca, string slug) =>
        Assert.Equal(slug, BrandSlugs.Slug(marca));

    [Theory]
    [InlineData("Mercedes-Benz")]
    [InlineData("BYD")]
    [InlineData("Land Rover")]
    [InlineData("JAC")]
    [InlineData("Chery")]
    public void Marca_sem_slug_confirmado_nao_tem_slug(string marca) =>
        Assert.Null(BrandSlugs.Slug(marca));

    [Theory]
    [InlineData("Mercedes-Benz")]
    [InlineData("Chery")]
    [InlineData("CAOA Chery")]
    [InlineData("Land Rover")]
    [InlineData("JAC")]
    [InlineData("Troller")]
    public void Marcas_sem_simpleicons_tem_arquivo_no_wikimedia(string marca) =>
        Assert.NotNull(BrandSlugs.UrlWikimedia(marca));

    [Fact]
    public async Task Primeiro_degrau_e_o_simpleicons()
    {
        var handler = HandlerFalso.Mapa(new()
        {
            ["cdn.simpleicons.org/honda"] = (HttpStatusCode.OK, "image/svg+xml", HandlerFalso.Texto("<svg>honda</svg>")),
        });
        var disco = new ArmazenamentoFalso();

        var logo = await Provedor(handler, disco).GetAsync("Honda", CancellationToken.None);

        Assert.Equal("simpleicons", logo.Source);
        Assert.Equal("image/svg+xml", logo.ContentType);
        Assert.Contains("brand-logos/v2/honda.svg", disco.Arquivos.Keys);
    }

    [Fact]
    public async Task Marca_do_mapa_manual_cai_no_wikimedia_sem_tentar_simpleicons()
    {
        var handler = HandlerFalso.Mapa(new()
        {
            ["Mercedes-Benz_Star"] = (HttpStatusCode.OK, "image/svg+xml", HandlerFalso.Texto("<svg>estrela</svg>")),
        });

        var logo = await Provedor(handler, new ArmazenamentoFalso()).GetAsync("Mercedes-Benz", CancellationToken.None);

        Assert.Equal("wikimedia", logo.Source);
        // Nenhuma chamada ao SimpleIcons: o 404 já está medido em APIS-EXTERNAS §4.1.
        Assert.DoesNotContain(handler.Chamadas, url => url.Contains("simpleicons", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Sem_nenhuma_fonte_o_ultimo_degrau_gera_svg_de_iniciais()
    {
        var handler = HandlerFalso.Mapa(new());     // tudo 404
        var disco = new ArmazenamentoFalso();

        var logo = await Provedor(handler, disco).GetAsync("BYD", CancellationToken.None);

        Assert.Equal("generated", logo.Source);
        Assert.Equal("image/svg+xml", logo.ContentType);
        var svg = Encoding.UTF8.GetString(logo.Content);
        Assert.Contains("<svg", svg);
        Assert.Contains("BYD", svg);

        // E NÃO é guardado — este é o conserto de 15/12/2026. Guardar o degrau 3 fazia de um
        // tropeço de rede um cache negativo de 90 dias: como o disco é o PRIMEIRO degrau, a fonte
        // real nunca mais era tentada. No ar, Hyundai e Honda vinham com as iniciais enquanto o
        // SimpleIcons respondia 200 para as duas.
        Assert.Empty(disco.Arquivos);
    }

    [Fact]
    public async Task O_svg_de_iniciais_nao_impede_a_fonte_real_de_ser_tentada_de_novo()
    {
        // A sequência exata do defeito: primeira chamada com a rede fora, segunda com ela de volta.
        var foraDoAr = HandlerFalso.Mapa(new());
        var disco = new ArmazenamentoFalso();

        var primeira = await Provedor(foraDoAr, disco).GetAsync("Hyundai", CancellationToken.None);
        Assert.Equal("generated", primeira.Source);

        var noAr = HandlerFalso.Mapa(new()
        {
            ["cdn.simpleicons.org/hyundai"] = (HttpStatusCode.OK, "image/svg+xml", HandlerFalso.Texto("<svg>hyundai</svg>")),
        });
        var segunda = await Provedor(noAr, disco).GetAsync("Hyundai", CancellationToken.None);

        Assert.Equal("simpleicons", segunda.Source);
    }

    [Fact]
    public async Task Nunca_devolve_vazio_mesmo_com_marca_desconhecida()
    {
        var logo = await Provedor(HandlerFalso.Mapa(new()), new ArmazenamentoFalso())
            .GetAsync("Marca Que Nao Existe", CancellationToken.None);

        Assert.NotEmpty(logo.Content);
    }

    [Fact]
    public async Task Segunda_chamada_sai_do_cache_em_disco_sem_tocar_a_rede()
    {
        var handler = HandlerFalso.Mapa(new()
        {
            ["cdn.simpleicons.org/fiat"] = (HttpStatusCode.OK, "image/svg+xml", HandlerFalso.Texto("<svg>fiat</svg>")),
        });
        var disco = new ArmazenamentoFalso();
        var provedor = Provedor(handler, disco);

        await provedor.GetAsync("Fiat", CancellationToken.None);
        var chamadasDepoisDaPrimeira = handler.Chamadas.Count;
        var segunda = await provedor.GetAsync("Fiat", CancellationToken.None);

        Assert.Equal("cache", segunda.Source);
        Assert.Equal(chamadasDepoisDaPrimeira, handler.Chamadas.Count);
    }

    [Theory]
    [InlineData("BYD", "BYD")]
    [InlineData("Mercedes-Benz", "MB")]
    [InlineData("Fiat", "FI")]
    [InlineData("CAOA Chery", "CC")]
    public void Iniciais_do_svg_gerado(string marca, string esperado) =>
        Assert.Equal(esperado, BrandSlugs.Iniciais(marca));

    [Fact]
    public void Svg_gerado_escapa_caracteres_perigosos()
    {
        var svg = BrandLogoProvider.SvgDeIniciais("<script>alert(1)</script>");

        Assert.DoesNotContain("<script>", svg);
        Assert.Contains("&lt;script&gt;", svg);
    }
}
