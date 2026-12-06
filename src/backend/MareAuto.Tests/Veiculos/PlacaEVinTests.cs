using MareAuto.API.Endpoints.Vehicles;
using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Tests.Veiculos;

/// <summary>
/// Placa nos dois formatos, placa estrangeira, ausência de placa e VIN (VEI-01, VEI-05, RN-03, RN-04).
/// A leitura de placa do endpoint é o que decide entre gravar normalizada, aceitar texto livre como
/// estrangeira ou recusar — por isso o teste é sobre <see cref="Mapeamentos.LerPlaca"/>, não só sobre
/// o <see cref="Placa"/> da fundação.
/// </summary>
public sealed class PlacaEVinTests
{
    [Theory]
    [InlineData("ABC1D23", "ABC1D23")]
    [InlineData("abc1d23", "ABC1D23")]
    [InlineData("ABC-1D23", "ABC1D23")]
    [InlineData(" abc 1d23 ", "ABC1D23")]
    public void Placa_mercosul_normaliza_e_identifica_o_formato(string entrada, string esperada)
    {
        var (placa, formato, erro) = Mapeamentos.LerPlaca(entrada);

        Assert.Null(erro);
        Assert.Equal(esperada, placa);
        Assert.Equal(PlateFormat.Mercosul, formato);
    }

    [Theory]
    [InlineData("ABC1234", "ABC1234")]
    [InlineData("abc-1234", "ABC1234")]
    public void Placa_antiga_normaliza_e_identifica_o_formato(string entrada, string esperada)
    {
        var (placa, formato, erro) = Mapeamentos.LerPlaca(entrada);

        Assert.Null(erro);
        Assert.Equal(esperada, placa);
        Assert.Equal(PlateFormat.Old, formato);
    }

    [Fact]
    public void Sem_placa_vale_veiculo_zero_km()
    {
        var (placa, formato, erro) = Mapeamentos.LerPlaca(null);

        Assert.Null(erro);
        Assert.Null(placa);
        Assert.Equal(PlateFormat.None, formato);
    }

    [Theory]
    [InlineData("AB123CD")]      // padrão argentino
    [InlineData("1234AB")]       // europeu curto
    [InlineData("MVD12345")]     // uruguaio
    public void Texto_que_nao_casa_com_os_padroes_brasileiros_entra_como_estrangeira(string entrada)
    {
        var (placa, formato, erro) = Mapeamentos.LerPlaca(entrada);

        Assert.Null(erro);
        Assert.Equal(PlateFormat.Foreign, formato);
        Assert.NotNull(placa);
    }

    [Fact]
    public void Placa_longa_demais_e_recusada_com_mensagem_em_portugues()
    {
        var (placa, formato, erro) = Mapeamentos.LerPlaca("ABCDEFGHIJKL1234");

        Assert.Null(placa);
        Assert.Equal(PlateFormat.None, formato);
        Assert.Equal("Placa inválida. Use AAA-9999 ou AAA9A99.", erro);
    }

    [Fact]
    public void Mesma_placa_nos_dois_padroes_e_reconhecida_como_o_mesmo_carro()
    {
        // Converter antiga → Mercosul é o que permite achar o carro digitado em qualquer grafia.
        Assert.True(Placa.Equivalentes("ABC1234", "ABC1C34"));
        Assert.False(Placa.Equivalentes("ABC1234", "ABC1D34"));
    }

    [Theory]
    [InlineData("93HFA66508Z123456")]
    [InlineData("9bwzzz377vt004251")]
    public void Vin_valido_e_normalizado_em_maiusculas(string entrada)
    {
        var vin = Documentos.NormalizarVin(entrada);

        Assert.NotNull(vin);
        Assert.Equal(17, vin!.Length);
        Assert.Equal(vin.ToUpperInvariant(), vin);
    }

    [Theory]
    [InlineData("93HFA66508Z12345")]        // 16 posições
    [InlineData("93HFA66508Z1234567")]      // 18 posições
    [InlineData("93IFA66508Z123456")]       // contém I
    [InlineData("93OFA66508Z123456")]       // contém O
    [InlineData("93QFA66508Z123456")]       // contém Q
    public void Vin_invalido_e_recusado(string entrada)
    {
        Assert.Null(Documentos.NormalizarVin(entrada));
        Assert.False(Documentos.VinValido(entrada));
    }
}
