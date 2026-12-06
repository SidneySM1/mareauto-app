using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Tests.Fundacao;

public class PlacaTests
{
    [Theory]
    [InlineData("abc-1234", "ABC1234", PlateFormat.Old)]
    [InlineData("ABC 1234", "ABC1234", PlateFormat.Old)]
    [InlineData("abc1d23", "ABC1D23", PlateFormat.Mercosul)]
    [InlineData("ABC-1D23", "ABC1D23", PlateFormat.Mercosul)]
    public void Normaliza_e_identifica_formato(string entrada, string esperado, PlateFormat formato)
    {
        Assert.Equal(esperado, Placa.Normalizar(entrada));
        Assert.Equal(formato, Placa.Formato(esperado));
        Assert.True(Placa.EhValida(entrada));
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("AB1234")]
    [InlineData("ABC12345")]
    [InlineData("1BC1234")]
    [InlineData("ABCD123")]
    [InlineData("ABC1DE3")]
    public void Rejeita_formatos_invalidos(string? entrada)
    {
        Assert.Null(Placa.Normalizar(entrada));
        Assert.False(Placa.EhValida(entrada));
        Assert.Equal(PlateFormat.None, Placa.Formato(entrada));
    }

    [Fact]
    public void Formata_para_exibicao()
    {
        Assert.Equal("ABC-1D23", Placa.Formatar("abc1d23"));
        Assert.Equal("ABC-1234", Placa.Formatar("abc1234"));
        Assert.Equal("xyz", Placa.Formatar("xyz"));  // inválida volta como veio
    }

    [Fact]
    public void Converte_entre_antiga_e_mercosul()
    {
        Assert.Equal("ABC1C34", Placa.ParaMercosul("ABC-1234"));
        Assert.Equal("ABC1A34", Placa.ParaMercosul("ABC1034"));
        Assert.Equal("ABC1J34", Placa.ParaMercosul("ABC1934"));
        Assert.Equal("ABC1D23", Placa.ParaMercosul("ABC1D23"));   // já Mercosul

        Assert.Equal("ABC1234", Placa.ParaAntiga("ABC1C34"));
        Assert.Equal("ABC1234", Placa.ParaAntiga("ABC1234"));     // já antiga
        Assert.Null(Placa.ParaAntiga("ABC1K34"));                 // K não existe no padrão antigo
    }

    [Fact]
    public void Equivalencia_entre_formatos()
    {
        Assert.True(Placa.Equivalentes("ABC-1234", "ABC1C34"));
        Assert.True(Placa.Equivalentes("abc1d23", "ABC-1D23"));
        Assert.False(Placa.Equivalentes("ABC1234", "ABC1235"));
        Assert.False(Placa.Equivalentes("ABC1234", null));
    }
}
