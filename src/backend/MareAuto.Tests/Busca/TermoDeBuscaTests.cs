using MareAuto.Infrastructure.Services.Search;

namespace MareAuto.Tests.Busca;

/// <summary>
/// Detecção do que o texto "parece ser" (BUS-01, API §22). É a regra que decide qual grupo a paleta
/// mostra primeiro; errar aqui faz a recepção digitar a placa e ver uma lista de clientes.
/// Teste puro: sem banco, roda em milissegundos.
/// </summary>
public class TermoDeBuscaTests
{
    [Theory]
    [InlineData("ABC1D23", "ABC1D23")]
    [InlineData("abc-1d23", "ABC1D23")]
    [InlineData("ABC1234", "ABC1234")]
    [InlineData("abc.1234", "ABC1234")]
    public void Placa_valida_nos_dois_formatos_vira_tipo_placa(string entrada, string normalizada)
    {
        var termo = TermoDeBusca.Ler(entrada);
        Assert.Equal(TipoDetectado.Placa, termo.Tipo);
        Assert.Equal(normalizada, termo.Placa);
        Assert.Equal("placa", TermoDeBusca.Chave(termo.Tipo));
    }

    [Theory]
    [InlineData("85999990000")]       // DDD + celular
    [InlineData("(85) 99999-0000")]   // com máscara
    [InlineData("5585999990000")]     // E.164 sem o "+"
    [InlineData("12345678909")]       // CPF: também leva ao cliente, então telefone serve
    public void So_digitos_com_8_ou_mais_vira_tipo_telefone(string entrada)
    {
        var termo = TermoDeBusca.Ler(entrada);
        Assert.Equal(TipoDetectado.Telefone, termo.Tipo);
        Assert.Equal("telefone", TermoDeBusca.Chave(termo.Tipo));
    }

    [Theory]
    [InlineData("1234", 1234)]
    [InlineData("#1234", 1234)]
    [InlineData("12", 12)]
    [InlineData("#99999999", 99999999)]   // com cerquilha é número mesmo com 8 dígitos
    public void Numero_curto_ou_com_cerquilha_vira_tipo_numero(string entrada, int numero)
    {
        var termo = TermoDeBusca.Ler(entrada);
        Assert.Equal(TipoDetectado.Numero, termo.Tipo);
        Assert.Equal(numero, termo.Numero);
        Assert.Equal("numero", TermoDeBusca.Chave(termo.Tipo));
    }

    [Theory]
    [InlineData("Civic")]
    [InlineData("José")]
    [InlineData("ABC1D2")]     // placa pela metade ainda é texto
    [InlineData("gol 2015")]
    [InlineData("ABC 1D23")]   // com espaço NÃO é placa (ver o teste abaixo)
    public void O_resto_e_texto(string entrada)
    {
        var termo = TermoDeBusca.Ler(entrada);
        Assert.Equal(TipoDetectado.Texto, termo.Tipo);
        Assert.Equal("texto", TermoDeBusca.Chave(termo.Tipo));
    }

    /// <summary>
    /// "GOL2015" casa com o padrão antigo de placa, e "gol 2015" é como se procura um Gol 2015. Por
    /// isso placa exige UM token: com espaço o termo é texto, e a forma colada (<c>TextoColado</c>) é
    /// o que ainda acha o carro de quem digitou a chapa separada.
    /// </summary>
    [Fact]
    public void Termo_com_espaco_nao_e_placa_mas_guarda_a_forma_colada()
    {
        var placaComEspaco = TermoDeBusca.Ler("ABC 1D23");
        Assert.Equal(TipoDetectado.Texto, placaComEspaco.Tipo);
        Assert.Null(placaComEspaco.Placa);
        Assert.True(placaComEspaco.TemEspaco);
        Assert.Equal("abc 1d23", placaComEspaco.Texto);
        Assert.Equal("abc1d23", placaComEspaco.TextoColado);

        var modeloComAno = TermoDeBusca.Ler("gol 2015");
        Assert.Equal(TipoDetectado.Texto, modeloComAno.Tipo);
        Assert.Equal("gol 2015", modeloComAno.Texto);

        // Sem espaço, colar não muda nada — e aí a busca faz uma consulta só.
        Assert.False(TermoDeBusca.Ler("Civic").TemEspaco);
    }

    [Fact]
    public void Numero_gigante_com_cerquilha_nao_estoura_e_cai_em_texto()
    {
        // "#99999999999999" não cabe em int: em vez de lançar, vira texto e a SearchText ainda tenta.
        var termo = TermoDeBusca.Ler("#99999999999999");
        Assert.Equal(TipoDetectado.Texto, termo.Tipo);
        Assert.Null(termo.Numero);
    }

    [Fact]
    public void Texto_normalizado_perde_acento_e_caixa()
    {
        var termo = TermoDeBusca.Ler("  José Antônio  ");
        Assert.Equal("José Antônio", termo.Original);
        Assert.Equal("jose antonio", termo.Texto);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("a")]
    [InlineData(null)]
    public void Menos_de_dois_caracteres_e_curto(string? entrada)
    {
        Assert.True(TermoDeBusca.Ler(entrada).Curto);
    }

    [Fact]
    public void Dois_caracteres_ja_valem()
    {
        Assert.False(TermoDeBusca.Ler("go").Curto);
        Assert.Equal(2, TermoDeBusca.MinimoDeCaracteres);
    }
}
