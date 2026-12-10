using System.Globalization;
using System.Text;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Quotes;

/// <summary>
/// A lista de itens do orçamento como ela aparece DENTRO da mensagem de WhatsApp
/// (<c>{{orcamento.itens}}</c>, ORC-11).
///
/// Por que existe: até aqui a mensagem dizia só o total e mandava o link. Para quem só queria dizer
/// "pode fazer", isso obriga a abrir uma página para ver o que vai pagar — e, pior, torna impossível
/// aprovar pela própria conversa, porque aprovar um número sem ver a conta não é aprovação. A lista
/// é o que torna honesto o "responda APROVO".
///
/// O limite de 1000 caracteres da mensagem (<see cref="MessageTemplate.TamanhoMaximo"/>) é levado a
/// sério AQUI, e não no corte do renderizador: cortar no meio de uma linha de item deixaria o
/// cliente lendo "3. Pastilhas de fr" e aprovando aquilo. Quando não cabe, a lista para numa linha
/// inteira e diz quantos ficaram de fora, com o link para ver todos.
/// </summary>
public static class ItensParaMensagem
{
    /// <summary>
    /// Quantas linhas de item no máximo. Oito linhas dão ~360 caracteres e deixam folga para
    /// saudação, total, validade e link dentro dos 1000.
    /// </summary>
    public const int MaximoDeLinhas = 8;

    /// <summary>
    /// Quebra de linha EXPLÍCITA, e não <c>AppendLine</c>: aquele usa <c>Environment.NewLine</c>,
    /// que é CRLF no Windows e LF no contêiner — a mesma mensagem sairia diferente conforme onde o
    /// processo roda, e o teste passaria num lugar e falharia no outro.
    /// </summary>
    private const char Quebra = '\n';

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>
    /// Monta o texto. Lista o que o cliente TEM DE DECIDIR (itens <c>Pending</c>), porque é disso
    /// que a mensagem trata — num round de autorização adicional sai só o que é novo, e não a
    /// repetição do que ele já aprovou semana passada.
    ///
    /// Devolve string vazia quando não há nada a decidir: o bloco <c>{{#orcamento.itens}}</c> do
    /// template some sozinho, em vez de deixar um buraco na mensagem.
    /// </summary>
    public static string Montar(IReadOnlyCollection<QuoteItem> itens, int maximoDeLinhas = MaximoDeLinhas)
    {
        var decidir = itens
            .Where(i => i.Type != QuoteItemType.Discount && i.ApprovalStatus == ApprovalStatus.Pending)
            .ToList();
        if (decidir.Count == 0) return string.Empty;

        var mostrar = Math.Clamp(maximoDeLinhas, 1, decidir.Count);
        var texto = new StringBuilder();

        for (var i = 0; i < mostrar; i++)
            texto.Append($"{i + 1}. {Linha(decidir[i])}").Append(Quebra);

        var sobraram = decidir.Count - mostrar;
        if (sobraram > 0)
            texto.Append($"+ mais {sobraram} {(sobraram == 1 ? "item" : "itens")} no link").Append(Quebra);

        // O desconto é linha própria (RN-13) e NÃO se decide. Sem ele aqui, a soma visível não
        // fecharia com o total logo abaixo, e mensagem que não fecha a conta gera ligação.
        var desconto = itens.Where(i => i.Type == QuoteItemType.Discount).Sum(i => Math.Abs(i.Total));
        if (desconto > 0) texto.Append($"Desconto — −{Dinheiro(desconto)}").Append(Quebra);

        return texto.ToString().TrimEnd();
    }

    /// <summary>"2× Filtro de óleo — R$ 62,00". A quantidade só aparece quando não é 1.</summary>
    private static string Linha(QuoteItem item)
    {
        var quantidade = item.Quantity == 1m ? string.Empty : $"{Numero(item.Quantity)}× ";
        return $"{quantidade}{item.Description.Trim()} — {Dinheiro(item.Total)}";
    }

    /// <summary>Sem zeros à toa: <c>2</c>, e não <c>2,00</c>; <c>1,5</c> para litro e hora.</summary>
    private static string Numero(decimal valor) =>
        valor == Math.Truncate(valor) ? valor.ToString("0", PtBr) : valor.ToString("0.##", PtBr);

    /// <summary>
    /// <c>R$ 1.289,90</c> com espaço COMUM. Mesmo motivo do renderizador de template: o <c>"C2"</c>
    /// do ICU devolve espaço inquebrável depois de "R$", que vira caractere estranho em alguns
    /// leitores de WhatsApp.
    /// </summary>
    private static string Dinheiro(decimal valor) => $"R$ {valor.ToString("N2", PtBr)}";
}
