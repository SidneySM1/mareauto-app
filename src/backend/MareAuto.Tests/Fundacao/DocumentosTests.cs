using MareAuto.Domain.Common;

namespace MareAuto.Tests.Fundacao;

public class DocumentosTests
{
    [Theory]
    [InlineData("529.982.247-25")]
    [InlineData("52998224725")]
    [InlineData("111.444.777-35")]
    public void Cpf_valido(string cpf) => Assert.True(Documentos.CpfValido(cpf));

    [Theory]
    [InlineData("111.111.111-11")]   // todos iguais
    [InlineData("123.456.789-00")]   // dígito errado
    [InlineData("529.982.247-2")]    // curto
    [InlineData("")]
    [InlineData(null)]
    public void Cpf_invalido(string? cpf) => Assert.False(Documentos.CpfValido(cpf));

    [Theory]
    [InlineData("11.222.333/0001-81")]
    [InlineData("11222333000181")]
    [InlineData("00.000.000/0001-91")]
    [InlineData("12.ABC.345/01DE-35")]  // CNPJ alfanumérico (Receita, 2026)
    public void Cnpj_valido(string cnpj) => Assert.True(Documentos.CnpjValido(cnpj));

    [Theory]
    [InlineData("11.222.333/0001-82")]
    [InlineData("00.000.000/0000-00")]
    [InlineData("12.ABC.345/01DE-36")]
    [InlineData("11.222.333/0001-8A")]  // DV precisa ser dígito
    [InlineData("1122233300018")]
    public void Cnpj_invalido(string cnpj) => Assert.False(Documentos.CnpjValido(cnpj));

    [Fact]
    public void Identifica_tipo_e_formata()
    {
        Assert.Equal(Documentos.Tipo.Cpf, Documentos.TipoDe("52998224725"));
        Assert.Equal(Documentos.Tipo.Cnpj, Documentos.TipoDe("11222333000181"));
        Assert.Equal(Documentos.Tipo.Nenhum, Documentos.TipoDe("123"));
        Assert.Equal("529.982.247-25", Documentos.FormatarCpf("52998224725"));
        Assert.Equal("11.222.333/0001-81", Documentos.FormatarCnpj("11222333000181"));
        Assert.True(Documentos.DocumentoValido("529.982.247-25"));
        Assert.True(Documentos.DocumentoValido("11.222.333/0001-81"));
    }

    [Theory]
    [InlineData("00123456789")]
    [InlineData("123456789")]       // formato antigo de 9 dígitos
    [InlineData("001.234.567-89")]
    public void Renavam_valido(string renavam) => Assert.True(Documentos.RenavamValido(renavam));

    [Theory]
    [InlineData("00123456780")]
    [InlineData("11111111111")]
    [InlineData("1234")]
    [InlineData("")]
    public void Renavam_invalido(string renavam) => Assert.False(Documentos.RenavamValido(renavam));

    [Fact]
    public void Vin_formato_e_digito_verificador()
    {
        Assert.True(Documentos.VinValido("1HGCM82633A004352"));
        Assert.True(Documentos.VinValido("1HGCM82633A004352", verificarDigito: true));
        Assert.True(Documentos.VinDigitoVerificadorValido("1hgcm82633a004352"));

        Assert.False(Documentos.VinValido("1HGCM82633A004352", verificarDigito: true) && Documentos.VinDigitoVerificadorValido("1HGCM82634A004352"));
        Assert.False(Documentos.VinValido("1HGCM8263IA004352"));   // contém I
        Assert.False(Documentos.VinValido("1HGCM82633A00435"));    // 16 posições
        Assert.False(Documentos.VinValido(null));

        // Chassi brasileiro sem dígito norte-americano passa no formato, não no dígito.
        Assert.True(Documentos.VinValido("9BWZZZ377VT004251"));
        Assert.Equal("9BWZZZ377VT004251", Documentos.NormalizarVin("9bwzzz377vt004251"));
    }
}
