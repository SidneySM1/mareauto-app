using MareAuto.Domain.Common;

namespace MareAuto.Tests.Fundacao;

public class TelefoneTests
{
    [Theory]
    [InlineData("(85) 99999-0000", "5585999990000")]
    [InlineData("85 9 9999-0000", "5585999990000")]
    [InlineData("+55 85 99999-0000", "5585999990000")]
    [InlineData("5585999990000", "5585999990000")]       // idempotente
    [InlineData("085 99999 0000", "5585999990000")]      // zero de operadora
    [InlineData("0 21 85 99999 0000", "5585999990000")]  // zero + código da operadora
    [InlineData("(85) 3333-4444", "558533334444")]       // fixo
    [InlineData("+55 11 2345-6789", "551123456789")]
    public void Normaliza_numeros_brasileiros_validos(string entrada, string esperado) =>
        Assert.Equal(esperado, Telefone.Normalizar(entrada));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("85 89999-0000")]       // celular sem o 9
    [InlineData("(20) 99999-0000")]     // DDD inexistente
    [InlineData("(85) 1333-4444")]      // fixo começando em 1
    [InlineData("+33 7 83 75 19 81")]   // francês com 11 dígitos
    [InlineData("999990000")]           // sem DDD
    [InlineData("55 85 99999 0000 1")]  // dígito a mais
    public void Rejeita_numeros_invalidos(string entrada) =>
        Assert.Null(Telefone.Normalizar(entrada));

    [Fact]
    public void Grupo_do_whatsapp_passa_intacto()
    {
        const string jid = "120363012345678901@g.us";
        Assert.Equal(jid, Telefone.Normalizar(jid));
        Assert.True(Telefone.EhGrupo(jid));
    }

    [Fact]
    public void Formata_e_mascara()
    {
        Assert.Equal("(85) 99999-0000", Telefone.Formatar("5585999990000"));
        Assert.Equal("(85) 3333-4444", Telefone.Formatar("558533334444"));
        Assert.Equal("(85) 9****-0000", Telefone.Mascarar("5585999990000"));
        Assert.Equal("(85) ****-4444", Telefone.Mascarar("558533334444"));
    }

    [Fact]
    public void Distingue_celular_de_fixo()
    {
        Assert.True(Telefone.EhCelular("5585999990000"));
        Assert.False(Telefone.EhCelular("558533334444"));
    }

    [Fact]
    public void Lista_de_ddds_nao_contem_os_inexistentes()
    {
        foreach (var ddd in new[] { "20", "23", "25", "26", "29", "30", "36", "39", "40", "50", "52", "56", "57", "58", "59", "60", "70", "72", "76", "78", "80", "90" })
            Assert.DoesNotContain(ddd, Telefone.DddsValidos);
        Assert.Equal(67, Telefone.DddsValidos.Count);
    }
}
