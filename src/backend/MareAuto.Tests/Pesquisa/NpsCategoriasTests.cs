using MareAuto.API.Common;
using MareAuto.API.Endpoints.Pesquisa;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Survey;

namespace MareAuto.Tests.Pesquisa;

/// <summary>
/// Faixas do NPS e textos da página pública — conta pura, sem banco. É a mesma regra que
/// <c>src/lib/labels/pesquisa.ts</c> repete no front, por isso vale travar aqui.
/// </summary>
public class NpsCategoriasTests
{
    [Theory]
    [InlineData((short)0, NpsCategory.Detractor)]
    [InlineData((short)6, NpsCategory.Detractor)]
    [InlineData((short)7, NpsCategory.Passive)]
    [InlineData((short)8, NpsCategory.Passive)]
    [InlineData((short)9, NpsCategory.Promoter)]
    [InlineData((short)10, NpsCategory.Promoter)]
    public void Faixa_da_nota(short nota, NpsCategory esperada) =>
        Assert.Equal(esperada, NpsCategorias.De(nota));

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(10, true)]
    [InlineData(11, false)]
    public void Nota_valida_e_de_0_a_10(int nota, bool valida) =>
        Assert.Equal(valida, NpsCategorias.NotaValida(nota));

    [Fact]
    public void Nps_e_promotores_menos_detratores_em_porcentagem()
    {
        Assert.Equal(100, NpsCategorias.Calcular(promotores: 5, neutros: 0, detratores: 0));
        Assert.Equal(-100, NpsCategorias.Calcular(0, 0, 5));
        Assert.Equal(0, NpsCategorias.Calcular(2, 1, 2));
        Assert.Equal(50, NpsCategorias.Calcular(3, 0, 1));   // (3 − 1) / 4 = 50
        Assert.Equal(33, NpsCategorias.Calcular(3, 2, 1));   // (3 − 1) / 6 = 33,33 → 33
        Assert.Equal(33, NpsCategorias.Calcular(1, 2, 0));   // 1 / 3 = 33,33 → 33
    }

    [Fact]
    public void Sem_resposta_nao_existe_nps() =>
        Assert.Null(NpsCategorias.Calcular(0, 0, 0));

    [Theory]
    [InlineData((short)10, "positivo")]
    [InlineData((short)8, "neutro")]
    [InlineData((short)2, "negativo")]
    public void Sentimento_cabe_nos_dez_caracteres_da_coluna(short nota, string esperado)
    {
        var sentimento = SurveyService.SentimentoPelaNota(nota);

        Assert.Equal(esperado, sentimento);
        Assert.True(sentimento.Length <= 10);
    }

    [Fact]
    public void Rotulos_em_pt_br()
    {
        Assert.Equal("Promotor", Rotulos.CategoriaNps(NpsCategory.Promoter));
        Assert.Equal("Neutro", Rotulos.CategoriaNps(NpsCategory.Passive));
        Assert.Equal("Detrator", Rotulos.CategoriaNps(NpsCategory.Detractor));
        Assert.Equal("Detrator", Rotulos.FaixaDaNota(6));
        Assert.Equal("—", Rotulos.Sentimento(null));
    }

    [Fact]
    public void Pergunta_e_agradecimento_nomeiam_a_oficina()
    {
        Assert.Equal("De 0 a 10, quanto você recomendaria a Maré Auto para um amigo?",
            PublicPesquisaEndpoints.Pergunta("Maré Auto"));

        Assert.Contains("Maré Auto", PublicPesquisaEndpoints.Agradecimento(10, "Maré Auto"));
        Assert.Contains("entrar em contato", PublicPesquisaEndpoints.Agradecimento(3, "Maré Auto"));
    }

    [Theory]
    [InlineData("Honda", "Civic", 2008, "Honda Civic 2008")]
    [InlineData("Fiat", "Strada", null, "Fiat Strada")]
    [InlineData(null, null, null, "seu veículo")]
    public void Veiculo_sai_como_o_template_escreve(string? marca, string? familia, int? ano, string esperado) =>
        Assert.Equal(esperado, PesquisaOsPort.Veiculo(marca, familia, ano));
}
