using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Quotes;

namespace MareAuto.Tests.Orcamento;

/// <summary>
/// As contas do orçamento (RN-12, RN-13, RN-16) sem banco. É o teste mais importante do módulo:
/// qualquer erro aqui vira dinheiro errado na nota do cliente.
/// </summary>
public class QuoteTotalsTests
{
    private static QuoteItem Item(QuoteItemType tipo, decimal qtd, decimal preco, decimal desconto = 0m,
        ApprovalStatus aprovacao = ApprovalStatus.Pending, ExecutionStatus execucao = ExecutionStatus.NotStarted,
        Urgency urgencia = Urgency.Recommended)
    {
        var item = new QuoteItem
        {
            Type = tipo,
            Quantity = qtd,
            UnitPrice = preco,
            Discount = desconto,
            ApprovalStatus = aprovacao,
            ExecutionStatus = execucao,
            Urgency = urgencia,
            Description = tipo.ToString(),
        };
        item.RecalcularTotal();
        return item;
    }

    [Fact]
    public void TotalDoItemEhQuantidadeVezesPrecoMenosDesconto()
    {
        // 2 × 189,90 = 379,80 − 19,80 de desconto = 360,00 (RN-12).
        var item = Item(QuoteItemType.Labor, 2m, 189.90m, desconto: 19.80m);
        Assert.Equal(360.00m, item.Total);
    }

    [Fact]
    public void LinhaDeDescontoEntraNegativa()
    {
        var item = Item(QuoteItemType.Discount, 1m, 50m);
        Assert.Equal(-50m, item.Total);
    }

    [Fact]
    public void SomaSeparaPorTipoEAbateDesconto()
    {
        var itens = new List<QuoteItem>
        {
            Item(QuoteItemType.Labor, 1m, 200m),
            Item(QuoteItemType.Part, 2m, 100m, desconto: 10m),
            Item(QuoteItemType.Fee, 1m, 30m),
            Item(QuoteItemType.ThirdParty, 1m, 1800m),
            Item(QuoteItemType.Discount, 1m, 70m),
        };

        var r = QuoteTotals.Somar(itens);

        Assert.Equal(200m, r.MaoDeObra);
        Assert.Equal(190m, r.Pecas);
        Assert.Equal(30m, r.Taxas);
        Assert.Equal(1800m, r.Terceiros);
        // Desconto total = desconto de linha (10) + linha de desconto (70).
        Assert.Equal(80m, r.Desconto);
        Assert.Equal(2150m, r.Total);
        Assert.Equal(4, r.Itens);
        Assert.Equal(2230m, r.Bruto);
    }

    [Fact]
    public void ItemPuladoNaoEntraNoTotal()
    {
        var itens = new List<QuoteItem>
        {
            Item(QuoteItemType.Labor, 1m, 200m, aprovacao: ApprovalStatus.Approved),
            Item(QuoteItemType.Labor, 1m, 300m, aprovacao: ApprovalStatus.Approved, execucao: ExecutionStatus.Skipped),
        };

        Assert.Equal(200m, QuoteTotals.Somar(itens).Total);
        Assert.Equal(200m, QuoteTotals.Aprovados(itens).Total);
    }

    [Fact]
    public void AprovadoSoSomaItemAprovado()
    {
        var itens = new List<QuoteItem>
        {
            Item(QuoteItemType.Labor, 1m, 200m, aprovacao: ApprovalStatus.Approved),
            Item(QuoteItemType.Part, 1m, 100m, aprovacao: ApprovalStatus.Rejected),
            Item(QuoteItemType.Part, 1m, 50m, aprovacao: ApprovalStatus.Deferred),
        };

        Assert.Equal(350m, QuoteTotals.Somar(itens).Total);
        Assert.Equal(200m, QuoteTotals.Aprovados(itens).Total);
    }

    [Fact]
    public void RecalcularGravaTotaisNaQuoteEOAprovado()
    {
        var quote = new Quote();
        var itens = new List<QuoteItem>
        {
            Item(QuoteItemType.Labor, 1m, 200m, aprovacao: ApprovalStatus.Approved),
            Item(QuoteItemType.Part, 1m, 100m),
        };

        QuoteTotals.Recalcular(quote, itens);

        Assert.Equal(200m, quote.LaborTotal);
        Assert.Equal(100m, quote.PartsTotal);
        Assert.Equal(300m, quote.Total);
        Assert.Equal(200m, quote.ApprovedTotal);
    }

    [Fact]
    public void AplicarNaOsEspelhaSoOsAprovados()
    {
        var os = new ServiceOrder();
        var itens = new List<QuoteItem>
        {
            Item(QuoteItemType.Labor, 1m, 200m, aprovacao: ApprovalStatus.Approved),
            Item(QuoteItemType.Part, 1m, 100m, aprovacao: ApprovalStatus.Rejected),
        };

        QuoteTotals.AplicarNaOs(os, itens);

        Assert.Equal(200m, os.Total);
        Assert.Equal(200m, os.LaborTotal);
        Assert.Equal(0m, os.PartsTotal);
    }

    // ── RN-13: limite de desconto ──

    [Fact]
    public void DescontoDentroDoLimiteNaoExigeAprovacao()
    {
        var itens = new List<QuoteItem> { Item(QuoteItemType.Labor, 1m, 1000m, desconto: 100m) };
        var r = QuoteTotals.Somar(itens);

        Assert.Equal(10m, r.PercentualDeDesconto);
        Assert.False(QuoteTotals.DescontoAcimaDoLimite(r, 10m));
    }

    [Fact]
    public void DescontoAcimaDoLimiteExigeAprovacao()
    {
        var itens = new List<QuoteItem> { Item(QuoteItemType.Labor, 1m, 1000m, desconto: 150m) };
        var r = QuoteTotals.Somar(itens);

        Assert.Equal(15m, r.PercentualDeDesconto);
        Assert.True(QuoteTotals.DescontoAcimaDoLimite(r, 10m));
    }

    [Fact]
    public void DescontoDivididoEntreLinhaEItemSomaParaOLimite()
    {
        // 8% na linha do item + 8% como linha de desconto = 16% efetivo: não dá para furar o limite
        // dividindo o desconto em dois lugares.
        var itens = new List<QuoteItem>
        {
            Item(QuoteItemType.Labor, 1m, 1000m, desconto: 80m),
            Item(QuoteItemType.Discount, 1m, 80m),
        };
        var r = QuoteTotals.Somar(itens);

        Assert.Equal(16m, r.PercentualDeDesconto);
        Assert.True(QuoteTotals.DescontoAcimaDoLimite(r, 10m));
    }

    [Fact]
    public void SemDescontoNuncaPassaDoLimite()
    {
        var itens = new List<QuoteItem> { Item(QuoteItemType.Labor, 1m, 1000m) };
        Assert.False(QuoteTotals.DescontoAcimaDoLimite(QuoteTotals.Somar(itens), 0m));
    }

    // ── RN-16: status por decisões ──

    [Fact]
    public void TodosAprovadosViraApproved()
    {
        var itens = new List<QuoteItem>
        {
            Item(QuoteItemType.Labor, 1m, 100m, aprovacao: ApprovalStatus.Approved),
            Item(QuoteItemType.Part, 1m, 100m, aprovacao: ApprovalStatus.Approved),
        };
        Assert.Equal(QuoteStatus.Approved, QuoteTotals.StatusPorDecisoes(itens, QuoteStatus.Sent));
    }

    [Fact]
    public void AlgumRecusadoComAlgumAprovadoViraPartiallyApproved()
    {
        var itens = new List<QuoteItem>
        {
            Item(QuoteItemType.Labor, 1m, 100m, aprovacao: ApprovalStatus.Approved),
            Item(QuoteItemType.Part, 1m, 100m, aprovacao: ApprovalStatus.Rejected),
        };
        Assert.Equal(QuoteStatus.PartiallyApproved, QuoteTotals.StatusPorDecisoes(itens, QuoteStatus.Sent));
    }

    [Fact]
    public void NenhumAprovadoViraRejected()
    {
        var itens = new List<QuoteItem>
        {
            Item(QuoteItemType.Labor, 1m, 100m, aprovacao: ApprovalStatus.Rejected),
            Item(QuoteItemType.Part, 1m, 100m, aprovacao: ApprovalStatus.Deferred),
        };
        Assert.Equal(QuoteStatus.Rejected, QuoteTotals.StatusPorDecisoes(itens, QuoteStatus.Sent));
    }

    [Fact]
    public void ItemPendenteMantemOrcamentoAberto()
    {
        var itens = new List<QuoteItem>
        {
            Item(QuoteItemType.Labor, 1m, 100m, aprovacao: ApprovalStatus.Pending),
            Item(QuoteItemType.Part, 1m, 100m, aprovacao: ApprovalStatus.Pending),
        };
        Assert.Equal(QuoteStatus.Sent, QuoteTotals.StatusPorDecisoes(itens, QuoteStatus.Sent));
    }

    [Fact]
    public void RoundPendenteComAprovadoAnteriorFicaParcial()
    {
        var itens = new List<QuoteItem>
        {
            Item(QuoteItemType.Labor, 1m, 100m, aprovacao: ApprovalStatus.Approved),
            Item(QuoteItemType.Labor, 1m, 149.90m, aprovacao: ApprovalStatus.Pending),
        };
        Assert.Equal(QuoteStatus.PartiallyApproved, QuoteTotals.StatusPorDecisoes(itens, QuoteStatus.Approved));
    }

    // ── RN-09 e ORC-07 ──

    [Fact]
    public void PrecoPorHoraUsaMinutos()
    {
        Assert.Equal(180m, QuoteTotals.PrecoPorHora(120m, 90));
        Assert.Equal(120m, QuoteTotals.PrecoPorHora(120m, 60));
    }

    [Fact]
    public void SinalUsaOAprovadoQuandoHaAprovacao()
    {
        Assert.Equal(100m, QuoteTotals.Sinal(totalAprovado: 500m, total: 800m, percentual: 20m));
        Assert.Equal(160m, QuoteTotals.Sinal(totalAprovado: 0m, total: 800m, percentual: 20m));
        Assert.Equal(0m, QuoteTotals.Sinal(totalAprovado: 500m, total: 800m, percentual: 0m));
    }

    [Fact]
    public void ArredondamentoEmCentavosEhMeioParaCima()
    {
        Assert.Equal(10.13m, QuoteTotals.Centavos(10.125m));
        Assert.Equal(0m, QuoteTotals.Centavos(0m));
        Assert.Equal(189.90m, QuoteTotals.Centavos(189.899m));
    }
}
