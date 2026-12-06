using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Vehicles.PlateLookup;

namespace MareAuto.Tests.Veiculos;

/// <summary>
/// Parser da consulta de placa (INTEGRACOES §3). Os provedores são pagos e mudam o formato sem avisar,
/// então o contrato aqui é: lê o que der, nunca lança, e guarda o <c>RawJson</c> íntegro.
/// </summary>
public sealed class LookupDePlacaTests
{
    private const string RespostaApiPlacas = """
        {
          "MARCA": "HONDA",
          "MODELO": "HONDA CIVIC LXL",
          "SUBMODELO": "CIVIC LXL 1.8",
          "ano": "2008",
          "anoModelo": "2008",
          "cor": "PRATA",
          "chassi": "93HFA66508Z123456",
          "municipio": "FORTALEZA",
          "uf": "CE",
          "placa": "ABC1D23",
          "extra": { "combustivel": "ALCOOL/GASOLINA" },
          "fipe": {
            "dados": [
              { "codigo_fipe": "014065-1", "texto_valor": "R$ 38.500,00", "texto_modelo": "Civic Sed. LXL/ LXL SE 1.8 Flex 16V Aut.", "ano_modelo": "2008", "score": 1 },
              { "codigo_fipe": "014999-9", "texto_valor": "R$ 1.000,00", "texto_modelo": "Outro", "score": 0.2 }
            ]
          }
        }
        """;

    [Fact]
    public void Resposta_da_api_placas_e_normalizada()
    {
        var r = PlateLookupParser.Converter("ABC1D23", PlateProviders.ApiPlacas, RespostaApiPlacas);

        Assert.NotNull(r);
        Assert.Equal("ABC1D23", r!.Plate);
        Assert.Equal("Honda", r.Brand);                        // Title Case
        Assert.Equal("Prata", r.Color);
        Assert.Equal(2008, r.ModelYear);
        Assert.Equal(FuelType.Flex, r.Fuel);                   // "ALCOOL/GASOLINA" → Flex
        Assert.Equal("93HFA66508Z123456", r.Chassis);
        Assert.Equal("Fortaleza", r.City);
        Assert.Equal("CE", r.State);
        Assert.Equal(PlateProviders.ApiPlacas, r.Source);
    }

    [Fact]
    public void Item_fipe_de_maior_score_e_o_escolhido()
    {
        var r = PlateLookupParser.Converter("ABC1D23", PlateProviders.ApiPlacas, RespostaApiPlacas);

        Assert.Equal("014065-1", r!.FipeCode);
        Assert.Equal(38500.00m, r.FipePrice);
        Assert.Equal("Civic Sed. LXL/ LXL SE 1.8 Flex 16V Aut.", r.FipeModelName);
    }

    [Fact]
    public void Com_codigo_fipe_a_confianca_e_alta()
    {
        var r = PlateLookupParser.Converter("ABC1D23", PlateProviders.ApiPlacas, RespostaApiPlacas);

        Assert.Equal(LookupConfidence.High, r!.Confidence);
    }

    [Fact]
    public void Sem_codigo_fipe_a_confianca_cai_para_media()
    {
        const string sem = """{ "MARCA": "FIAT", "MODELO": "UNO VIVACE", "anoModelo": "2013" }""";

        var r = PlateLookupParser.Converter("DEM0001", PlateProviders.ApiPlacas, sem);

        Assert.Equal(LookupConfidence.Medium, r!.Confidence);
        Assert.Null(r.FipeCode);
    }

    [Fact]
    public void Marca_repetida_no_modelo_sai_da_familia()
    {
        var r = PlateLookupParser.Converter("ABC1D23", PlateProviders.ApiPlacas, RespostaApiPlacas);

        // "HONDA CIVIC LXL" com marca "Honda" → família "Civic", não "Honda".
        Assert.Equal("Civic", r!.ModelFamily);
    }

    [Fact]
    public void Resposta_da_api_brasil_vem_embrulhada_em_response_e_e_desembrulhada()
    {
        const string corpo = """
            { "response": { "MARCA": "TOYOTA", "MODELO": "COROLLA XEI", "anoModelo": "2017",
              "cor": "BRANCO", "combustivel": "GASOLINA", "chassi": "9BRBL3HE2H0123456", "uf": "sp" } }
            """;

        var r = PlateLookupParser.Converter("DEM0003", PlateProviders.ApiBrasil, corpo);

        Assert.NotNull(r);
        Assert.Equal("Toyota", r!.Brand);
        Assert.Equal("Corolla", r.ModelFamily);
        Assert.Equal(FuelType.Gasoline, r.Fuel);
        Assert.Equal("SP", r.State);
    }

    [Fact]
    public void Campos_ausentes_viram_nulo_sem_excecao()
    {
        const string corpo = """{ "MARCA": "JAC" }""";

        var r = PlateLookupParser.Converter("DEM0005", PlateProviders.ApiPlacas, corpo);

        Assert.NotNull(r);
        Assert.Equal("JAC", r!.Brand);          // sigla curta preservada em maiúsculas
        Assert.Null(r.Model);
        Assert.Null(r.ModelYear);
        Assert.Null(r.FipePrice);
        Assert.Equal(LookupConfidence.Low, r.Confidence);
    }

    [Fact]
    public void Json_invalido_ou_sem_veiculo_devolve_nulo_em_vez_de_quebrar()
    {
        Assert.Null(PlateLookupParser.Converter("DEM0007", PlateProviders.ApiPlacas, "isto não é json"));
        Assert.Null(PlateLookupParser.Converter("DEM0007", PlateProviders.ApiPlacas, "{}"));
        Assert.Null(PlateLookupParser.Converter("DEM0007", PlateProviders.ApiPlacas, """{ "mensagem": "placa não encontrada" }"""));
    }

    [Fact]
    public void Raw_json_e_guardado_integro_para_reprocessar()
    {
        var r = PlateLookupParser.Converter("ABC1D23", PlateProviders.ApiPlacas, RespostaApiPlacas);

        // Decisão PLANO §6.27: a resposta crua fica inteira, sem recorte.
        Assert.Equal(RespostaApiPlacas, r!.RawJson);
    }

    [Fact]
    public async Task Provedor_none_responde_sem_provedor_e_nao_bloqueia_o_cadastro()
    {
        var provedor = new NoneProvider();

        var saida = await provedor.LookupAsync(Guid.CreateVersion7(), "ABC1D23", CancellationToken.None);

        Assert.Equal(PlateLookupStatus.NotConfigured, saida.Status);
        Assert.Null(saida.Result);
        Assert.False(provedor.IsConfigured(Guid.CreateVersion7()));
    }
}
