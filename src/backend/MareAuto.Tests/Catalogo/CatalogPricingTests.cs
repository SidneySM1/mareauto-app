using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Catalog;

namespace MareAuto.Tests.Catalogo;

/// <summary>
/// Contas de preço do catálogo (CAT-01, CAT-02): preço por hora do serviço e markup da peça. São as
/// duas contas que aparecem no orçamento do cliente, então erram em centavos ou não erram.
/// </summary>
public sealed class CatalogPricingTests
{
    private static ServiceCatalogItem Servico(PriceType tipo, int minutos, decimal preco = 0m, decimal? valorHora = null) => new()
    {
        Code = "X",
        Name = "Serviço",
        Category = "Motor",
        PriceType = tipo,
        StandardMinutes = minutos,
        Price = preco,
        HourlyRate = valorHora,
    };

    [Fact]
    public void Preco_por_hora_usa_o_valor_hora_da_oficina_quando_o_item_nao_tem()
    {
        var servico = Servico(PriceType.Hourly, 240);

        // 4 h × R$ 120,00 = R$ 480,00
        Assert.Equal(480m, CatalogPricing.PrecoDoServico(servico, 120m));
        Assert.Equal(120m, CatalogPricing.ValorHora(servico, 120m));
    }

    [Fact]
    public void Preco_por_hora_usa_o_valor_hora_do_proprio_item_quando_informado()
    {
        var servico = Servico(PriceType.Hourly, 90, valorHora: 180m);

        // 1,5 h × R$ 180,00 = R$ 270,00
        Assert.Equal(270m, CatalogPricing.PrecoDoServico(servico, 120m));
        Assert.Equal(180m, CatalogPricing.ValorHora(servico, 120m));
    }

    [Theory]
    [InlineData(30, 120, 60)]      // meia hora
    [InlineData(45, 120, 90)]      // 45 min
    [InlineData(10, 150, 25)]      // 10 min a 150/h
    [InlineData(100, 133.33, 222.22)] // arredonda para centavos
    public void Preco_por_hora_arredonda_para_centavos(int minutos, decimal valorHora, decimal esperado)
    {
        var servico = Servico(PriceType.Hourly, minutos);
        Assert.Equal(esperado, CatalogPricing.PrecoDoServico(servico, valorHora));
    }

    [Fact]
    public void Preco_fixo_ignora_o_valor_hora()
    {
        var servico = Servico(PriceType.Fixed, 30, preco: 189.90m);
        Assert.Equal(189.90m, CatalogPricing.PrecoDoServico(servico, 500m));
    }

    [Fact]
    public void AtualizarPreco_grava_o_calculado_no_item()
    {
        var servico = Servico(PriceType.Hourly, 120);
        CatalogPricing.AtualizarPreco(servico, 120m);
        Assert.Equal(240m, servico.Price);
    }

    [Fact]
    public void Markup_sobre_o_custo_da_o_preco_de_venda()
    {
        Assert.Equal(90m, CatalogPricing.PrecoComMarkup(50m, 80m));
        Assert.Equal(60m, CatalogPricing.PrecoComMarkup(50m, 20m));
        Assert.Equal(28.90m, CatalogPricing.PrecoComMarkup(17m, 70m));
    }

    [Fact]
    public void Markup_e_deduzido_do_custo_e_do_preco()
    {
        Assert.Equal(80m, CatalogPricing.MarkupDe(50m, 90m));
        Assert.Equal(0m, CatalogPricing.MarkupDe(50m, 50m));
        // Sem custo não há markup para mostrar (e não divide por zero).
        Assert.Null(CatalogPricing.MarkupDe(null, 90m));
        Assert.Null(CatalogPricing.MarkupDe(0m, 90m));
    }

    [Fact]
    public void Conciliar_com_markup_mandando_recalcula_o_preco_de_venda()
    {
        var peca = new Part { Sku = "P1", Name = "Peça", CostPrice = 50m, MarkupPercent = 80m, SalePrice = 0m };
        CatalogPricing.Conciliar(peca, markupManda: true);

        Assert.Equal(90m, peca.SalePrice);
        Assert.Equal(80m, peca.MarkupPercent);
    }

    [Fact]
    public void Conciliar_com_preco_mandando_deduz_o_markup()
    {
        var peca = new Part { Sku = "P1", Name = "Peça", CostPrice = 50m, MarkupPercent = 10m, SalePrice = 90m };
        CatalogPricing.Conciliar(peca, markupManda: false);

        Assert.Equal(90m, peca.SalePrice);
        Assert.Equal(80m, peca.MarkupPercent);
    }

    [Fact]
    public void Reajuste_percentual_arredonda_para_centavos()
    {
        Assert.Equal(108.50m, CatalogPricing.Reajustar(100m, 8.5m));
        Assert.Equal(95m, CatalogPricing.Reajustar(100m, -5m));
        Assert.Equal(31.35m, CatalogPricing.Reajustar(28.50m, 10m));
    }
}
