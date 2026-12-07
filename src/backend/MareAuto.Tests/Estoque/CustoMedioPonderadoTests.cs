using MareAuto.Infrastructure.Services.Stock;

namespace MareAuto.Tests.Estoque;

/// <summary>
/// A aritmética do custo médio ponderado (EST-01), testada na função PURA
/// <see cref="StockService.CustoMedioPonderado"/>, sem banco.
///
/// POR QUE ESTE ARQUIVO EXISTE SEPARADO: custo médio errado não quebra tela nenhuma. Ele contamina
/// preço de peça, comissão e relatório de margem, e ninguém percebe por meses — quando percebe, o
/// histórico já está todo torto. Então a conta é testada aqui, caso de borda por caso de borda, antes
/// de qualquer teste de integração.
/// </summary>
public class CustoMedioPonderadoTests
{
    [Fact]
    public void Primeira_entrada_define_o_custo()
    {
        // Peça nova: sem saldo e sem custo anterior, a entrada MANDA.
        Assert.Equal(28.90m, StockService.CustoMedioPonderado(0m, null, 10m, 28.90m));
    }

    [Fact]
    public void Entrada_com_custo_diferente_pondera_pelas_quantidades()
    {
        // 10 a 20,00 + 10 a 30,00 = 20 a 25,00.
        Assert.Equal(25.00m, StockService.CustoMedioPonderado(10m, 20.00m, 10m, 30.00m));
    }

    [Fact]
    public void Entrada_menor_puxa_menos_a_media()
    {
        // 90 a 10,00 + 10 a 20,00 = 100 a 11,00 (e não 15,00, que seria a média simples).
        Assert.Equal(11.00m, StockService.CustoMedioPonderado(90m, 10.00m, 10m, 20.00m));
    }

    [Fact]
    public void Quantidade_fracionada_pondera_igual()
    {
        // Óleo em litros: 2,5 L a 18,90 + 1,5 L a 22,50 = 4 L a 20,25.
        Assert.Equal(20.25m, StockService.CustoMedioPonderado(2.5m, 18.90m, 1.5m, 22.50m));
    }

    [Fact]
    public void Saldo_zero_nao_mistura_com_o_custo_antigo()
    {
        // O estoque acabou e a peça voltou mais caro: carregar o custo do lote que já foi todo
        // consumido deixaria o preço preso no passado.
        Assert.Equal(40.00m, StockService.CustoMedioPonderado(0m, 25.00m, 5m, 40.00m));
    }

    [Fact]
    public void Saldo_negativo_tambem_deixa_a_entrada_definir_o_custo()
    {
        // Saldo negativo é inventário torto; ponderar por ele daria média negativa ou absurda.
        Assert.Equal(40.00m, StockService.CustoMedioPonderado(-3m, 25.00m, 5m, 40.00m));
    }

    [Fact]
    public void Entrada_sem_custo_mantem_o_custo_medio()
    {
        // Devolução de cliente, brinde do fornecedor: não há preço para ponderar. Tratar ausência
        // como zero jogaria o custo para baixo e o markup inteiro iria com ele.
        Assert.Equal(25.00m, StockService.CustoMedioPonderado(10m, 25.00m, 5m, null));
    }

    [Fact]
    public void Entrada_com_custo_zero_define_o_custo_quando_informado_de_proposito()
    {
        // Zero INFORMADO é diferente de zero AUSENTE: "chegou de graça" pondera como zero.
        Assert.Equal(16.67m, StockService.CustoMedioPonderado(10m, 25.00m, 5m, 0m));
    }

    [Fact]
    public void Quantidade_zero_ou_negativa_nao_e_entrada()
    {
        Assert.Equal(25.00m, StockService.CustoMedioPonderado(10m, 25.00m, 0m, 40.00m));
        Assert.Equal(25.00m, StockService.CustoMedioPonderado(10m, 25.00m, -5m, 40.00m));
    }

    [Fact]
    public void Custo_anterior_zero_ou_nulo_deixa_a_entrada_definir()
    {
        Assert.Equal(40.00m, StockService.CustoMedioPonderado(10m, null, 5m, 40.00m));
        Assert.Equal(40.00m, StockService.CustoMedioPonderado(10m, 0m, 5m, 40.00m));
    }

    [Fact]
    public void Arredonda_em_duas_casas_para_longe_do_zero()
    {
        // (1 × 10,00 + 2 × 10,01) ÷ 3 = 10,00666… → 10,01 (regra comercial brasileira).
        Assert.Equal(10.01m, StockService.CustoMedioPonderado(1m, 10.00m, 2m, 10.01m));

        // (3 × 10,00 + 1 × 10,01) ÷ 4 = 10,0025 → 10,00.
        Assert.Equal(10.00m, StockService.CustoMedioPonderado(3m, 10.00m, 1m, 10.01m));
    }

    [Fact]
    public void Nao_acumula_erro_em_entradas_sucessivas()
    {
        // Três compras seguidas de valores feios: a média final tem de bater com a conta direta
        // feita sobre as três, dentro de um centavo.
        var custo = StockService.CustoMedioPonderado(0m, null, 7m, 13.33m);
        custo = StockService.CustoMedioPonderado(7m, custo, 11m, 17.77m);
        custo = StockService.CustoMedioPonderado(18m, custo, 5m, 21.11m);

        var direta = (7m * 13.33m + 11m * 17.77m + 5m * 21.11m) / 23m;
        Assert.True(Math.Abs(custo!.Value - direta) <= 0.01m, $"custo médio {custo} longe de {direta}");
    }

    [Theory]
    [InlineData("In", 5, 5)]
    [InlineData("Return", 5, 5)]
    [InlineData("Reservation", 5, 5)]
    [InlineData("Out", 5, -5)]
    [InlineData("ReservationRelease", 5, -5)]
    public void Sinal_vem_do_tipo(string tipo, decimal entrada, decimal esperado)
    {
        var enumerado = Enum.Parse<Domain.Enums.StockMovementType>(tipo);
        Assert.Equal(esperado, StockService.ComSinal(enumerado, entrada));

        // Mesmo recebendo valor negativo, o tipo manda: não existe "entrada negativa".
        Assert.Equal(esperado, StockService.ComSinal(enumerado, -entrada));
    }

    [Fact]
    public void Ajuste_preserva_o_sinal_informado()
    {
        // O ajuste é o DELTA da contagem: para cima ou para baixo, como veio.
        Assert.Equal(3m, StockService.ComSinal(Domain.Enums.StockMovementType.Adjustment, 3m));
        Assert.Equal(-3m, StockService.ComSinal(Domain.Enums.StockMovementType.Adjustment, -3m));
    }

    [Fact]
    public void Quantidade_arredonda_em_tres_casas()
    {
        Assert.Equal(1.235m, StockService.Quantidade(1.2345m));
        Assert.Equal(0.001m, StockService.Quantidade(0.0005m));
    }
}
