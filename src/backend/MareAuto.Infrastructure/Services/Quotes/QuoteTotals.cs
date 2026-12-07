using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Quotes;

/// <summary>
/// As CONTAS do orçamento (RN-12 e RN-13), sem banco e sem HTTP: serviço, endpoint, seed, job e teste
/// chamam daqui para não existirem dois arredondamentos do mesmo valor no sistema.
///
/// Duas somas convivem e é importante não confundi-las:
/// <list type="bullet">
///   <item><b>Totais da Quote</b> — TODOS os itens da versão, por tipo (é o que o balcão vê na
///   <c>TotalsBar</c> enquanto monta);</item>
///   <item><b>Totais da OS</b> — apenas os itens <see cref="ApprovalStatus.Approved"/> (é o que a
///   oficina vai cobrar, e o que a entrega e os relatórios usam).</item>
/// </list>
///
/// O desconto aparece de DUAS formas: por linha (<see cref="QuoteItem.Discount"/>) e como linha
/// própria (<see cref="QuoteItemType.Discount"/>, que entra negativa). O percentual efetivo de
/// RN-13 soma as duas sobre o bruto — senão daria para furar o limite dividindo o desconto.
/// </summary>
public static class QuoteTotals
{
    /// <summary>Arredonda para centavos (meio para cima), como a oficina cobra.</summary>
    public static decimal Centavos(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero);

    /// <summary>Totais por tipo. <see cref="Desconto"/> é sempre positivo e já está abatido do <see cref="Total"/>.</summary>
    /// <param name="MaoDeObra">Itens <c>Labor</c>, líquidos do desconto de linha.</param>
    /// <param name="Pecas">Itens <c>Part</c>.</param>
    /// <param name="Taxas">Itens <c>Fee</c>.</param>
    /// <param name="Terceiros">Itens <c>ThirdParty</c> ("Serviços de terceiros").</param>
    /// <param name="Desconto">Desconto total (linhas + descontos de item).</param>
    /// <param name="Total">O que fecha a conta.</param>
    /// <param name="Bruto">Soma de quantidade × preço antes de qualquer desconto.</param>
    /// <param name="Itens">Quantas linhas entraram (fora as de desconto).</param>
    public sealed record Resultado(
        decimal MaoDeObra,
        decimal Pecas,
        decimal Taxas,
        decimal Terceiros,
        decimal Desconto,
        decimal Total,
        decimal Bruto,
        int Itens)
    {
        public static readonly Resultado Vazio = new(0m, 0m, 0m, 0m, 0m, 0m, 0m, 0);

        /// <summary>Percentual efetivo de desconto sobre o bruto (RN-13). Bruto zero → 0.</summary>
        public decimal PercentualDeDesconto =>
            Bruto <= 0m ? 0m : Math.Round(Desconto / Bruto * 100m, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Soma as linhas informadas. Itens <c>Skipped</c> não entram (RN-24: não foi feito, não se
    /// cobra), e a linha de desconto entra pelo módulo do seu total.
    /// </summary>
    public static Resultado Somar(IEnumerable<QuoteItem> itens)
    {
        decimal maoDeObra = 0m, pecas = 0m, taxas = 0m, terceiros = 0m, descontoDeLinha = 0m, descontoDeItem = 0m, bruto = 0m;
        var contagem = 0;

        foreach (var item in itens)
        {
            if (item.ExecutionStatus == ExecutionStatus.Skipped) continue;

            var valorDaLinha = Centavos(item.Total);

            if (item.Type == QuoteItemType.Discount)
            {
                descontoDeLinha += Math.Abs(valorDaLinha);
                continue;
            }

            contagem++;
            bruto += Centavos(item.Quantity * item.UnitPrice);
            descontoDeItem += Math.Abs(Centavos(item.Discount));

            switch (item.Type)
            {
                case QuoteItemType.Labor: maoDeObra += valorDaLinha; break;
                case QuoteItemType.Part: pecas += valorDaLinha; break;
                case QuoteItemType.Fee: taxas += valorDaLinha; break;
                case QuoteItemType.ThirdParty: terceiros += valorDaLinha; break;
            }
        }

        var total = Centavos(maoDeObra + pecas + taxas + terceiros - descontoDeLinha);
        return new Resultado(
            Centavos(maoDeObra), Centavos(pecas), Centavos(taxas), Centavos(terceiros),
            Centavos(descontoDeItem + descontoDeLinha), total, Centavos(bruto), contagem);
    }

    /// <summary>
    /// Recalcula <see cref="QuoteItem.Total"/> de cada linha e grava os totais no
    /// <see cref="Quote"/> (todos os itens) e o <see cref="Quote.ApprovedTotal"/> (só os aprovados).
    /// Chamar SEMPRE depois de mexer em item, preço, desconto ou decisão.
    /// </summary>
    public static Resultado Recalcular(Quote quote, IReadOnlyCollection<QuoteItem> itens)
    {
        foreach (var item in itens) item.RecalcularTotal();

        var todos = Somar(itens);
        quote.LaborTotal = todos.MaoDeObra;
        quote.PartsTotal = todos.Pecas;
        quote.FeesTotal = todos.Taxas;
        quote.ThirdPartyTotal = todos.Terceiros;
        quote.DiscountTotal = todos.Desconto;
        quote.Total = todos.Total;
        quote.ApprovedTotal = Aprovados(itens).Total;
        return todos;
    }

    /// <summary>Totais apenas dos itens aprovados — o que a OS cobra (RN-12).</summary>
    public static Resultado Aprovados(IEnumerable<QuoteItem> itens) =>
        Somar(itens.Where(i => i.ApprovalStatus == ApprovalStatus.Approved));

    /// <summary>
    /// Espelha na OS os totais dos itens APROVADOS da Quote vigente (RN-12). O módulo <c>orcamento</c>
    /// é o dono destes campos da <see cref="ServiceOrder"/> — está escrito assim em
    /// <c>ServiceOrder.LaborTotal</c> e seguintes.
    /// </summary>
    public static void AplicarNaOs(ServiceOrder os, IReadOnlyCollection<QuoteItem> itens)
    {
        var aprovados = Aprovados(itens);
        os.LaborTotal = aprovados.MaoDeObra;
        os.PartsTotal = aprovados.Pecas;
        os.FeesTotal = aprovados.Taxas;
        os.ThirdPartyTotal = aprovados.Terceiros;
        os.DiscountTotal = aprovados.Desconto;
        os.Total = aprovados.Total;
    }

    /// <summary>
    /// RN-16 — status da Quote a partir das decisões: nenhum item decidido segue como está; todos
    /// aprovados → <c>Approved</c>; algum aprovado com recusado/adiado → <c>PartiallyApproved</c>;
    /// nenhum aprovado → <c>Rejected</c>.
    /// </summary>
    public static QuoteStatus StatusPorDecisoes(IReadOnlyCollection<QuoteItem> itens, QuoteStatus atual)
    {
        var decidiveis = itens.Where(i => i.Type != QuoteItemType.Discount).ToList();
        if (decidiveis.Count == 0) return atual;

        var aprovados = decidiveis.Count(i => i.ApprovalStatus == ApprovalStatus.Approved);
        var pendentes = decidiveis.Count(i => i.ApprovalStatus == ApprovalStatus.Pending);

        // Ainda há item esperando o cliente: o orçamento continua aberto (round em andamento).
        if (pendentes > 0 && aprovados > 0) return QuoteStatus.PartiallyApproved;
        if (pendentes > 0) return atual;

        if (aprovados == decidiveis.Count) return QuoteStatus.Approved;
        return aprovados > 0 ? QuoteStatus.PartiallyApproved : QuoteStatus.Rejected;
    }

    /// <summary>
    /// RN-13 — desconto efetivo passou do limite da oficina? Limite 0 ou negativo = sem limite
    /// configurado (qualquer desconto exige a permissão), por isso o caso é tratado explicitamente.
    /// </summary>
    public static bool DescontoAcimaDoLimite(Resultado totais, decimal limitePercent) =>
        totais.Desconto > 0m && totais.PercentualDeDesconto > Math.Max(0m, limitePercent);

    /// <summary>RN-09 — preço da mão de obra por hora: valor-hora × minutos ÷ 60.</summary>
    public static decimal PrecoPorHora(decimal valorHora, int minutos) =>
        Centavos(valorHora * minutos / 60m);

    /// <summary>
    /// Valor do sinal exigido no link de aprovação (ORC-07): percentual sobre o total APROVADO (ou,
    /// quando nada foi aprovado ainda, sobre o total do orçamento). 0 = não exige.
    /// </summary>
    public static decimal Sinal(decimal totalAprovado, decimal total, decimal percentual)
    {
        if (percentual <= 0m) return 0m;
        var baseDeCalculo = totalAprovado > 0m ? totalAprovado : total;
        return Centavos(baseDeCalculo * percentual / 100m);
    }
}
