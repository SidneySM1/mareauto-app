using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Vehicles;
using MareAuto.Infrastructure.Services.Vehicles.Fipe;

namespace MareAuto.Tests.Veiculos;

/// <summary>
/// Família derivada do nome FIPE (RN-05 / VEI-03) e conversões da tabela FIPE (APIS-EXTERNAS §1).
/// A família é o que vai para a headline do Radar, para os cards e para a busca da prévia na
/// Wikipedia: errar aqui estraga a feature inteira de imagem do modelo.
/// </summary>
public sealed class ModelFamilyETabelaFipeTests
{
    [Theory]
    [InlineData("Civic Sed. LXL/ LXL SE 1.8 Flex 16V Aut.", "Civic")]
    [InlineData("Corolla XEi 2.0 Flex 16V Aut.", "Corolla")]
    [InlineData("Onix Hatch LT 1.0 8V Flex 5p", "Onix")]
    [InlineData("HB20 Comfort Plus 1.0 Flex 12V 5p", "HB20")]
    [InlineData("Strada Working 1.4 Flex 8V CE", "Strada")]
    [InlineData("T-Cross Comfortline 1.0 TSI Flex Aut.", "T-Cross")]
    public void Familia_e_a_primeira_palavra_do_nome_fipe(string modelo, string esperada) =>
        Assert.Equal(esperada, ModelFamily.Derivar(modelo));

    [Theory]
    // Nome curto (≤ 3) ou numérico junta a segunda palavra, como manda RN-05…
    [InlineData("C3 Picasso GLX 1.6 Flex 16V 5p", "C3 Picasso")]
    [InlineData("208 Griffe 1.6 Flex 16V 5p Aut.", "208 Griffe")]
    [InlineData("CG 160 Titan", "CG 160")]
    [InlineData("Biz 125 ES", "Biz 125")]
    [InlineData("Ka SE 1.0 Flex 12V 5p", "Ka SE")]
    // …mas nunca quando a segunda palavra é especificação técnica: "Gol 1.0" não é nome de modelo.
    [InlineData("Gol 1.0 Flex 12V 5p", "Gol")]
    [InlineData("Gol 1.6 Power Flex 8V 4p", "Gol")]
    [InlineData("Uno 1.0 Flex 8V 4p", "Uno")]
    public void Nome_curto_ou_numerico_junta_a_segunda_palavra_util(string modelo, string esperada) =>
        Assert.Equal(esperada, ModelFamily.Derivar(modelo));

    [Fact]
    public void Familia_composta_guarda_a_primeira_palavra_para_a_busca_de_imagem()
    {
        // "Peugeot 208 Griffe" costuma não ter página; "Peugeot 208" tem. O provedor de imagem usa
        // esta primeira palavra como última tentativa.
        Assert.Equal("208", ModelFamily.PrimeiraPalavra("208 Griffe 1.6 Flex"));
        Assert.Equal("Civic", ModelFamily.PrimeiraPalavra("Civic Sed. LXL 1.8 Flex"));
    }

    [Fact]
    public void Familia_nunca_passa_de_40_caracteres()
    {
        var familia = ModelFamily.Derivar(new string('A', 80) + " Coisa");

        Assert.True(familia.Length <= ModelFamily.TamanhoMaximo);
    }

    [Fact]
    public void Familia_informada_pelo_usuario_tem_prioridade_sobre_a_derivada()
    {
        Assert.Equal("Civic", ModelFamily.OuDerivar("Civic", "Qualquer Outro Nome"));
        Assert.Equal("Qualquer", ModelFamily.OuDerivar("  ", "Qualquer Outro Nome"));
    }

    [Fact]
    public void Entrada_vazia_devolve_familia_vazia()
    {
        Assert.Equal(string.Empty, ModelFamily.Derivar(null));
        Assert.Equal(string.Empty, ModelFamily.Derivar("   "));
    }

    // ───────────────────────── Preço da FIPE ─────────────────────────

    [Theory]
    [InlineData("R$ 66.084,00", 66084.00)]
    [InlineData("R$ 38.500,00", 38500.00)]
    [InlineData("R$ 1.234.567,89", 1234567.89)]
    [InlineData("66.084", 66084)]
    [InlineData("66084.00", 66084.00)]
    [InlineData("R$ 9.990,50", 9990.50)]
    public void Preco_em_texto_vira_decimal(string texto, decimal esperado) =>
        Assert.Equal(esperado, FipePrecos.Converter(texto));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("R$")]
    [InlineData("consultar")]
    public void Preco_sem_digito_devolve_nulo(string? texto) =>
        Assert.Null(FipePrecos.Converter(texto));

    [Theory]
    [InlineData("Gasolina", FuelType.Gasoline)]
    [InlineData("Álcool", FuelType.Ethanol)]
    [InlineData("Diesel", FuelType.Diesel)]
    [InlineData("Flex", FuelType.Flex)]
    [InlineData("ALCOOL/GASOLINA", FuelType.Flex)]
    [InlineData("GNV", FuelType.Cng)]
    [InlineData("Híbrido", FuelType.Hybrid)]
    [InlineData("Elétrico", FuelType.Electric)]
    public void Combustivel_em_texto_vira_enum(string texto, FuelType esperado) =>
        Assert.Equal(esperado, FipePrecos.Combustivel(texto));

    [Theory]
    [InlineData(VehicleCategory.Car, "cars")]
    [InlineData(VehicleCategory.Pickup, "cars")]
    [InlineData(VehicleCategory.Suv, "cars")]
    [InlineData(VehicleCategory.Van, "cars")]
    [InlineData(VehicleCategory.LightUtility, "cars")]
    [InlineData(VehicleCategory.Motorcycle, "motorcycles")]
    public void Tipo_da_tabela_fipe_vem_da_categoria(VehicleCategory categoria, string esperado) =>
        Assert.Equal(esperado, FipePrecos.Tipo(categoria));

    [Theory]
    [InlineData("2013-1", 2013)]
    [InlineData("2008-3", 2008)]
    public void Ano_vem_do_codigo_fipe(string codigo, int esperado) =>
        Assert.Equal(esperado, FipePrecos.AnoDoCodigo(codigo));

    [Fact]
    public void Codigo_32000_e_zero_km_e_vale_o_ano_corrente() =>
        Assert.Equal(DateTime.UtcNow.Year, FipePrecos.AnoDoCodigo("32000-1"));

    [Fact]
    public void Corpo_de_erro_da_fipe_nao_e_falha_e_sim_ausencia_de_dado()
    {
        Assert.True(FipeClient.EhCorpoDeErro("{\"error\":\"recurso não encontrado para a referência informada\"}"));
        Assert.False(FipeClient.EhCorpoDeErro("{\"price\":\"R$ 66.084,00\",\"model\":\"Civic\"}"));
        Assert.False(FipeClient.EhCorpoDeErro("[{\"code\":\"25\",\"name\":\"Honda\"}]"));
    }

    [Fact]
    public void Marca_da_fipe_casa_com_o_nome_do_provedor_de_placa()
    {
        var marcas = new List<Domain.Abstractions.FipeBrand>
        {
            new("25", "Honda"),
            new("59", "VW - VolksWagen"),
            new("23", "GM - Chevrolet"),
        };

        Assert.Equal("25", FipeClient.EscolherMarca(marcas, "HONDA")?.Code);
        Assert.Equal("59", FipeClient.EscolherMarca(marcas, "Volkswagen")?.Code);
        Assert.Equal("23", FipeClient.EscolherMarca(marcas, "chevrolet")?.Code);
        Assert.Null(FipeClient.EscolherMarca(marcas, "Lada"));
    }

    [Fact]
    public void Jaro_winkler_aproxima_nome_abreviado_do_nome_completo()
    {
        // É o limiar de 0,85 de INTEGRACOES §4 sobre os 2 primeiros tokens.
        Assert.True(Similaridade.JaroWinkler("civic sed", "civic sed") >= 0.99);
        Assert.True(Similaridade.JaroWinkler("civic lxl", "civic sed") >= 0.7);
        Assert.True(Similaridade.JaroWinkler("corolla xei", "gol 1") < 0.85);
    }
}
