using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Catalog;

/// <summary>
/// Contas de preço do catálogo (CAT-01, CAT-02) em um lugar só, sem banco: preço por hora do serviço
/// e markup da peça. O endpoint e o seed chamam daqui para o valor gravado e o exibido nunca
/// discordarem.
/// </summary>
public static class CatalogPricing
{
    /// <summary>Arredonda para centavos (meio para cima), como a oficina cobra.</summary>
    public static decimal Centavos(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Valor-hora que vale para o serviço: o do próprio item ou, quando nulo, o padrão da oficina
    /// (<c>TenantSettings.DefaultHourlyRate</c>).
    /// </summary>
    public static decimal ValorHora(ServiceCatalogItem servico, decimal valorHoraPadrao) =>
        servico.HourlyRate ?? valorHoraPadrao;

    /// <summary>
    /// Preço do serviço: fixo devolve o próprio <c>Price</c>; por hora devolve valor-hora × tempo
    /// padrão (minutos ÷ 60). Tempo zero por hora dá zero — o endpoint exige minutos &gt; 0 nesse caso.
    /// </summary>
    public static decimal PrecoDoServico(ServiceCatalogItem servico, decimal valorHoraPadrao) =>
        servico.PriceType == PriceType.Hourly
            ? Centavos(ValorHora(servico, valorHoraPadrao) * servico.StandardMinutes / 60m)
            : Centavos(servico.Price);

    /// <summary>Grava em <see cref="ServiceCatalogItem.Price"/> o preço calculado (chamado antes de salvar).</summary>
    public static void AtualizarPreco(ServiceCatalogItem servico, decimal valorHoraPadrao) =>
        servico.Price = PrecoDoServico(servico, valorHoraPadrao);

    /// <summary>Preço de venda a partir do custo e do markup: 50,00 + 80% = 90,00.</summary>
    public static decimal PrecoComMarkup(decimal custo, decimal markupPercent) =>
        Centavos(custo * (1m + markupPercent / 100m));

    /// <summary>Markup implícito entre custo e preço de venda: 50,00 → 90,00 = 80%. Custo 0/nulo → nulo.</summary>
    public static decimal? MarkupDe(decimal? custo, decimal precoVenda) =>
        custo is null or <= 0m ? null : Math.Round((precoVenda / custo.Value - 1m) * 100m, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Fecha custo, markup e preço de venda da peça com uma regra só: com custo e markup
    /// informados, o preço vem da conta; com custo e preço, o markup é deduzido. Quem manda é o
    /// campo que a pessoa acabou de mexer (<paramref name="markupManda"/>).
    /// </summary>
    public static void Conciliar(Part peca, bool markupManda)
    {
        if (markupManda && peca.CostPrice is > 0m && peca.MarkupPercent is not null)
        {
            peca.SalePrice = PrecoComMarkup(peca.CostPrice.Value, peca.MarkupPercent.Value);
            return;
        }

        peca.SalePrice = Centavos(peca.SalePrice);
        peca.MarkupPercent = MarkupDe(peca.CostPrice, peca.SalePrice);
    }

    /// <summary>Aplica o percentual de reajuste sobre um preço (8,5% em 100,00 → 108,50).</summary>
    public static decimal Reajustar(decimal preco, decimal percentual) =>
        Centavos(preco * (1m + percentual / 100m));
}
