using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Quotes;

/// <summary>
/// A impressão digital do que foi ENVIADO ao cliente (ORC-12).
///
/// Serve a uma pergunta só, e ela é a que torna o "responda APROVO" defensável: <b>o cliente está
/// aprovando aquilo que leu?</b>
///
/// Sem isto, o roteiro de erro é banal e caro: a oficina manda o orçamento com dois itens, o
/// cliente lê no semáforo, e enquanto ele digita a resposta alguém acrescenta um terceiro item de
/// R$ 900. O "APROVO" chegaria depois e aprovaria os três. O cliente não concordou com aquilo, a
/// oficina não tem como provar que concordou, e a conversa acaba no balcão.
///
/// Por isso o envio carimba <see cref="Quote.SentContentHash"/>, e a aprovação por resposta só
/// vale quando o conteúdo de agora bate com o carimbo. Mudou qualquer coisa — item, preço,
/// quantidade, desconto — a palavra não aprova nada e a recepção é avisada para falar com o
/// cliente. Pelo LINK não existe esse risco: lá o cliente vê a tela no momento de decidir.
/// </summary>
public static class ConteudoDoOrcamento
{
    /// <summary>
    /// SHA-256 das linhas que o cliente vê. Entra tudo que muda o que ele decide: a versão do
    /// orçamento, e de cada item a descrição, a quantidade e o total.
    ///
    /// NÃO entra o <c>ApprovalStatus</c>: ele muda justamente quando o cliente decide, e um hash
    /// que mudasse com a decisão nunca fecharia. Entra a lista de itens ORDENADA por id, porque a
    /// ordem de leitura do banco não é promessa de ninguém.
    /// </summary>
    public static string Hash(Quote quote, IEnumerable<QuoteItem> itens)
    {
        // Desconto entra como qualquer outra linha: ele muda o que o cliente vai pagar.
        var linhas = itens
            .OrderBy(i => i.Id)
            .Select(i => string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"{i.Id}|{i.Description.Trim()}|{i.Quantity}|{i.Total}|{i.Type}"));

        return AcceptanceRecord.Hash([
            "quote",
            quote.Id.ToString(),
            quote.Version.ToString(System.Globalization.CultureInfo.InvariantCulture),
            .. linhas,
        ]);
    }
}
