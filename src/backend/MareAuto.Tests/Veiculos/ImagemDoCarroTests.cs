using MareAuto.API.Common;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Services.Storage;
using Microsoft.Extensions.Configuration;

namespace MareAuto.Tests.Veiculos;

/// <summary>
/// A URL da foto do carro tem de vir ASSINADA (VEI-09).
///
/// Este teste existe por um defeito que passou pela API inteira sem nenhum vermelho: o endpoint
/// devolvia <c>/api/arquivos/{chave}</c>, o DTO estava certo, o teste de render passava — e a lista
/// mostrava silhueta em todo carro com foto. É que <c>GET /api/arquivos</c> autoriza por token na
/// query OU por sessão, e um <c>&lt;img src&gt;</c> não manda <c>Authorization</c>: a requisição da
/// imagem sai anônima e volta 404, sem erro em lugar nenhum.
///
/// Por isso o que se mede aqui é o <c>?t=</c>. Sem ele a tela some com a foto em silêncio.
/// </summary>
public class ImagemDoCarroTests
{
    private static LocalFileStorage Storage() => new(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Storage:Root"] = Path.Combine(Path.GetTempPath(), "mare-testes-foto"),
            ["Storage:UrlSecret"] = "segredo-de-teste-que-nao-vai-para-lugar-nenhum",
        })
        .Build());

    [Fact]
    public void A_url_da_foto_do_carro_vem_assinada()
    {
        var v = new Vehicle { PhotoStorageKey = "tenants/abc/os/2026/12/frente.jpg" };

        var url = ImagemDoCarro.Url(Storage(), v);

        Assert.NotNull(url);
        Assert.Contains("/api/arquivos/tenants/abc/os/2026/12/frente.jpg", url);
        Assert.Contains("?t=", url);
    }

    [Fact]
    public void Sem_foto_real_devolve_null_para_cair_na_imagem_do_modelo()
    {
        Assert.Null(ImagemDoCarro.Url(Storage(), new Vehicle { PhotoStorageKey = null }));
        Assert.Null(ImagemDoCarro.Url(Storage(), new Vehicle { PhotoStorageKey = "" }));
        // Veículo nulo acontece em resumo de OS sem veículo; não pode estourar.
        Assert.Null(ImagemDoCarro.Url(Storage(), (Vehicle?)null));
    }

    [Fact]
    public void A_mesma_assinatura_vale_para_as_fotos_da_galeria()
    {
        // As miniaturas da ficha e do popover são `<img>` como qualquer outra: mesma regra.
        var url = ImagemDoCarro.Url(Storage(), "tenants/abc/os/2026/12/traseira.jpg");

        Assert.Contains("?t=", url);
    }
}
