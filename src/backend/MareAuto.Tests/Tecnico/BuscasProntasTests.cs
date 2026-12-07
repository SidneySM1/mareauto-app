using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Tecnico;

namespace MareAuto.Tests.Tecnico;

/// <summary>
/// As buscas prontas da biblioteca técnica. O que estes testes travam é o que faz a feature valer
/// algo: cair na ABA DE IMAGENS quando se procura diagrama (diagrama é imagem), montar o termo com
/// o que o sistema já sabe do veículo, e **não** oferecer busca quando não se sabe nada dele — uma
/// busca por "diagrama elétrico" sem dizer de que carro manda a pessoa para o lixo e queima a
/// confiança na tela.
/// </summary>
public class BuscasProntasTests
{
    private static readonly BuscasProntas.Veiculo Cg160 =
        new("Honda", "CG 160", "CG 160 FAN 160 ESDi", 2018, VehicleCategory.Motorcycle);

    private static readonly BuscasProntas.Veiculo Gol =
        new("Volkswagen", "Gol", "GOL 1.6 MI TOTAL FLEX 8V 4P", 2012, VehicleCategory.Car);

    private static BuscasProntas.Busca Buscar(IReadOnlyList<BuscasProntas.Busca> buscas, BuscasProntas.TipoDeBusca tipo) =>
        buscas.Single(b => b.Tipo == tipo);

    [Fact]
    public void Diagrama_cai_na_aba_de_imagens_em_todos_os_buscadores()
    {
        var ddg = Buscar(BuscasProntas.Para(Cg160), BuscasProntas.TipoDeBusca.Diagrama);
        var google = Buscar(BuscasProntas.Para(Cg160, null, BuscasProntas.Buscador.Google), BuscasProntas.TipoDeBusca.Diagrama);
        var bing = Buscar(BuscasProntas.Para(Cg160, null, BuscasProntas.Buscador.Bing), BuscasProntas.TipoDeBusca.Diagrama);

        // Cada buscador liga a aba de imagens de um jeito diferente; errar o parâmetro devolve uma
        // lista de páginas web, que é justamente o que a pessoa já conseguia fazer sozinha.
        Assert.Contains("ia=images", ddg.Url);
        Assert.Contains("udm=2", google.Url);
        Assert.Contains("/images/search", bing.Url);
    }

    [Fact]
    public void Manual_e_torque_vao_para_busca_normal_e_video_vai_para_o_youtube()
    {
        var buscas = BuscasProntas.Para(Gol);

        Assert.DoesNotContain("ia=images", Buscar(buscas, BuscasProntas.TipoDeBusca.Manual).Url);
        Assert.DoesNotContain("ia=images", Buscar(buscas, BuscasProntas.TipoDeBusca.Torque).Url);
        Assert.StartsWith("https://www.youtube.com/results?search_query=", Buscar(buscas, BuscasProntas.TipoDeBusca.Video).Url);
    }

    [Fact]
    public void O_termo_usa_a_familia_e_nao_a_versao_completa_da_fipe()
    {
        var termo = Buscar(BuscasProntas.Para(Gol), BuscasProntas.TipoDeBusca.Manual).Termo;

        // "Volkswagen Gol 2012" acha; "GOL 1.6 MI TOTAL FLEX 8V 4P" é sufixo de tabela de preço e
        // só estreita a busca até não sobrar nada.
        Assert.Contains("Volkswagen", termo);
        Assert.Contains("Gol", termo);
        Assert.Contains("2012", termo);
        Assert.DoesNotContain("TOTAL FLEX", termo);
    }

    [Fact]
    public void Sem_familia_cai_no_modelo()
    {
        var semFamilia = new BuscasProntas.Veiculo("Yamaha", null, "FACTOR 150 UBS", 2021, VehicleCategory.Motorcycle);

        Assert.Contains("FACTOR 150 UBS", Buscar(BuscasProntas.Para(semFamilia), BuscasProntas.TipoDeBusca.Manual).Termo);
    }

    [Fact]
    public void O_sistema_escolhido_entra_no_termo_e_no_rotulo()
    {
        var comFreio = Buscar(BuscasProntas.Para(Cg160, "freios"), BuscasProntas.TipoDeBusca.Diagrama);

        Assert.Contains("freios", comFreio.Termo);
        Assert.Equal("Diagrama de freios", comFreio.Rotulo);

        // Sem sistema, o diagrama procura por elétrica (é o diagrama que a oficina procura mais) e
        // leva as DUAS palavras usadas no Brasil — quem escreveu a apostila pode ter usado só uma.
        var semSistema = Buscar(BuscasProntas.Para(Cg160), BuscasProntas.TipoDeBusca.Diagrama);
        Assert.Contains("diagrama", semSistema.Termo);
        Assert.Contains("esquema elétrico", semSistema.Termo);
        Assert.Equal("Diagrama elétrico", semSistema.Rotulo);
    }

    [Fact]
    public void Veiculo_sem_nenhum_dado_nao_gera_busca_nenhuma()
    {
        Assert.Empty(BuscasProntas.Para(new BuscasProntas.Veiculo(null, null, null, null, null)));
        Assert.Empty(BuscasProntas.Para(new BuscasProntas.Veiculo("  ", " ", "", null, VehicleCategory.Car)));
    }

    [Fact]
    public void So_a_marca_ja_gera_busca()
    {
        // Pior que busca estreita é não ter botão: "Honda diagrama elétrico" ainda é um começo.
        var buscas = BuscasProntas.Para(new BuscasProntas.Veiculo("Honda", null, null, null, VehicleCategory.Motorcycle));

        Assert.NotEmpty(buscas);
        Assert.Contains("Honda", Buscar(buscas, BuscasProntas.TipoDeBusca.Diagrama).Termo);
    }

    [Fact]
    public void Ano_absurdo_nao_entra_no_termo()
    {
        var zerado = new BuscasProntas.Veiculo("Fiat", "Uno", null, 0, VehicleCategory.Car);

        Assert.DoesNotContain("0", Buscar(BuscasProntas.Para(zerado), BuscasProntas.TipoDeBusca.Manual).Termo);
    }

    [Fact]
    public void O_termo_vai_codificado_na_url()
    {
        var url = Buscar(BuscasProntas.Para(Cg160, "injeção eletrônica"), BuscasProntas.TipoDeBusca.Diagrama).Url;

        // Espaço e acento crus na query quebram o link no WhatsApp e em alguns navegadores.
        Assert.DoesNotContain(" ", url);
        Assert.DoesNotContain("ç", url);
        Assert.DoesNotContain("ã", url);
    }

    [Fact]
    public void Cada_tipo_aparece_uma_vez_so_e_toda_url_e_https()
    {
        var buscas = BuscasProntas.Para(Cg160, "motor");

        Assert.Equal(buscas.Count, buscas.Select(b => b.Tipo).Distinct().Count());
        Assert.All(buscas, b => Assert.StartsWith("https://", b.Url));
        Assert.All(buscas, b => Assert.False(string.IsNullOrWhiteSpace(b.Rotulo)));
    }

    // ── Sites de referência (pedido do dono em 07/12/2026) ────────────────────────────────────
    //
    // "Manuais e diagramas só buscam no duckduck? não é possível pegar um site referência?" — com
    // três exemplos, entre eles `manualpdf.com.br/mercedes/sprinter-2018/manual`. O padrão de URL
    // daquele site é previsível e foi conferido; o nome da FIPE, não: lá a Mercedes é `mercedes`, e
    // os aliases (`/mercedes-benz`, `/vw`, `/gm`) **redirecionam para a HOME**.

    [Fact]
    public void Marca_mapeada_ganha_LINK_DIRETO_do_manual_do_modelo()
    {
        var sprinter = new BuscasProntas.Veiculo("Mercedes-Benz", "Sprinter", "Sprinter 415 CDI", 2018, VehicleCategory.Van);

        var direto = Buscar(BuscasProntas.Para(sprinter), BuscasProntas.TipoDeBusca.ManualDoModelo);

        // O exemplo que o dono mandou, montado pelo sistema.
        Assert.Equal("https://www.manualpdf.com.br/mercedes/sprinter-2018/manual", direto.Url);
    }

    [Fact]
    public void O_slug_do_modelo_vira_url_sem_acento_e_sem_espaco()
    {
        var direto = Buscar(BuscasProntas.Para(Cg160), BuscasProntas.TipoDeBusca.ManualDoModelo);

        Assert.Equal("https://www.manualpdf.com.br/honda/cg-160-2018/manual", direto.Url);
    }

    [Theory]
    [InlineData("VW - VolksWagen", "volkswagen")]
    [InlineData("GM - Chevrolet", "chevrolet")]
    [InlineData("Citroën", "citroen")]
    [InlineData("Mercedes-Benz", "mercedes")]
    public void O_nome_da_FIPE_e_traduzido_para_o_slug_do_site(string marcaFipe, string slug)
    {
        // Sem esta tradução, "VW - VolksWagen" montaria `/vw---volkswagen/…` — e `/vw` cai na HOME.
        var v = new BuscasProntas.Veiculo(marcaFipe, "Modelo", null, 2015, VehicleCategory.Car);

        var direto = Buscar(BuscasProntas.Para(v), BuscasProntas.TipoDeBusca.ManualDoModelo);

        Assert.Contains($"/{slug}/", direto.Url);
    }

    [Fact]
    public void Marca_FORA_do_mapa_nao_ganha_link_chutado()
    {
        // Chutar o slug mandaria a recepção para a home de um site de manuais, e parecer que o
        // sistema achou o manual é pior que não oferecer o botão.
        var exotica = new BuscasProntas.Veiculo("JAC", "T40", null, 2019, VehicleCategory.Car);
        var buscas = BuscasProntas.Para(exotica);

        Assert.DoesNotContain(buscas, b => b.Tipo == BuscasProntas.TipoDeBusca.ManualDoModelo);
        Assert.DoesNotContain(buscas, b => b.Tipo == BuscasProntas.TipoDeBusca.SiteDaMontadora);
        // E continua com as buscas genéricas, que sempre funcionam.
        Assert.Contains(buscas, b => b.Tipo == BuscasProntas.TipoDeBusca.Diagrama);
        Assert.Contains(buscas, b => b.Tipo == BuscasProntas.TipoDeBusca.Manual);
    }

    [Fact]
    public void Sem_ANO_nao_ha_link_direto_porque_a_url_ficaria_quebrada()
    {
        var semAno = new BuscasProntas.Veiculo("Honda", "Civic", null, null, VehicleCategory.Car);
        var buscas = BuscasProntas.Para(semAno);

        // `/honda/civic-/manual` não é link, é erro.
        Assert.DoesNotContain(buscas, b => b.Tipo == BuscasProntas.TipoDeBusca.ManualDoModelo);
        // A busca no site da montadora não depende do ano e continua lá.
        Assert.Contains(buscas, b => b.Tipo == BuscasProntas.TipoDeBusca.SiteDaMontadora);
    }

    [Fact]
    public void A_busca_no_site_da_montadora_restringe_ao_dominio_e_nao_repete_a_marca()
    {
        var noSite = Buscar(BuscasProntas.Para(Gol), BuscasProntas.TipoDeBusca.SiteDaMontadora);

        Assert.Contains("site%3Avw.com.br", noSite.Url);
        Assert.Equal("No site da Volkswagen", noSite.Rotulo);
        // Dentro do site da VW, "Volkswagen" no termo só estreita sem informar.
        Assert.DoesNotContain("olkswagen", noSite.Termo);
        Assert.Contains("Gol", noSite.Termo);
    }

    [Fact]
    public void Fusivel_tem_busca_PROPRIA_e_vai_para_imagens()
    {
        // O dono citou o diagrama de fusíveis como o resultado mais útil que achou — é procura
        // própria, não um "diagrama" qualquer.
        var f = Buscar(BuscasProntas.Para(Cg160), BuscasProntas.TipoDeBusca.Fusiveis);

        Assert.Contains("fus", f.Termo);
        Assert.Contains("ia=images", f.Url);
    }

    [Fact]
    public void Os_de_referencia_vem_ANTES_das_buscas_genericas()
    {
        // Link direto vale mais que busca, e busca num site que só publica manual vale mais que
        // busca na internet inteira — então a ordem da lista é a ordem da tela.
        var buscas = BuscasProntas.Para(Gol, "freios");

        Assert.Equal(BuscasProntas.TipoDeBusca.ManualDoModelo, buscas[0].Tipo);
        Assert.Equal(BuscasProntas.TipoDeBusca.SiteDaMontadora, buscas[1].Tipo);
    }
}
