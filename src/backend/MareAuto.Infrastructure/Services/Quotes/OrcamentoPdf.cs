using System.Globalization;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace MareAuto.Infrastructure.Services.Quotes;

/// <summary>
/// O orçamento em PDF (ORC-13) — o DOCUMENTO que acompanha a mensagem.
///
/// Divisão de papéis, e ela é deliberada: a mensagem é o que o cliente lê no semáforo, o link é
/// onde ele DECIDE (item a item, com prova), e o PDF é o que ele arquiva e encaminha. Cliente
/// pessoa jurídica precisa de arquivo para anexar no financeiro dele; um link não serve para isso,
/// e uma conversa de WhatsApp menos ainda.
///
/// Por que PDF gerado aqui e não o HTML de impressão: o HTML de <c>/os/{id}/imprimir</c> continua
/// sendo o caminho de IMPRIMIR na oficina, e é a OS inteira (check-in, fotos, garantias, termo).
/// Este é um documento curto e de um assunto só — o orçamento —, e precisa existir como ARQUIVO
/// para a uazapi poder buscá-lo e entregar no WhatsApp. Navegador não gera arquivo no servidor.
///
/// <b>Licença</b>: QuestPDF Community, gratuita para empresa com faturamento anual abaixo de
/// US$ 1 milhão. O registro é feito uma vez, no construtor estático.
/// </summary>
public static class OrcamentoPdf
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    static OrcamentoPdf() => QuestPDF.Settings.License = LicenseType.Community;

    /// <summary>Tudo que o documento mostra, já resolvido por quem chama.</summary>
    /// <param name="Oficina">Cabeçalho: nome, telefone e endereço da oficina.</param>
    /// <param name="ComoAprovar">
    /// A frase final com o link e, quando a aprovação por resposta estiver valendo (ORC-12), o
    /// "ou responda APROVO". Vem pronta porque quem sabe se o atalho vale é o módulo de envio.
    /// </param>
    public sealed record Dados(
        string OficinaNome,
        string? OficinaTelefone,
        string? OficinaEndereco,
        int NumeroDaOs,
        string ClienteNome,
        string? VeiculoDescricao,
        string? VeiculoPlaca,
        int? VeiculoKm,
        DateTime EmitidoEm,
        DateTime? ValidoAte,
        bool Estimativa,
        IReadOnlyList<Linha> Itens,
        decimal Total,
        string? ComoAprovar,
        string? Observacoes);

    /// <param name="Decidido">Rótulo da decisão já tomada ("Aprovado", "Recusado"), ou vazio.</param>
    public sealed record Linha(string Descricao, decimal Quantidade, decimal Total, string? Urgencia, string? Decidido);

    public static byte[] Gerar(Dados d) =>
        Document.Create(doc => doc.Page(p =>
        {
            p.Size(PageSizes.A4);
            p.Margin(1.6f, Unit.Centimetre);
            // SEM `FontFamily`: a fonte padrão do QuestPDF (Lato) vem EMBUTIDA no pacote. Pedir
            // Calibri, Arial ou qualquer fonte de sistema estoura no contêiner, que não tem
            // fonte nenhuma instalada — e é no contêiner que a API roda.
            p.DefaultTextStyle(t => t.FontSize(10).FontColor(Colors.Grey.Darken4));

            p.Header().Element(e => Cabecalho(e, d));
            p.Content().PaddingVertical(14).Element(e => Corpo(e, d));
            p.Footer().Element(e => Rodape(e, d));
        })).GeneratePdf();

    private static void Cabecalho(IContainer c, Dados d) =>
        c.Column(col =>
        {
            col.Item().Row(r =>
            {
                r.RelativeItem().Column(esq =>
                {
                    esq.Item().Text(d.OficinaNome).FontSize(16).SemiBold();
                    var contato = string.Join(" · ", new[] { d.OficinaTelefone, d.OficinaEndereco }
                        .Where(x => !string.IsNullOrWhiteSpace(x)));
                    if (contato.Length > 0) esq.Item().Text(contato).FontSize(9).FontColor(Colors.Grey.Darken1);
                });

                r.ConstantItem(170).AlignRight().Column(dir =>
                {
                    // "Estimativa" não é "Orçamento": o cliente precisa saber, no título, que o
                    // valor pode mudar depois de o carro ser avaliado (ORC-05).
                    dir.Item().Text(d.Estimativa ? "Estimativa" : "Orçamento").FontSize(16).SemiBold();
                    dir.Item().Text($"OS nº {d.NumeroDaOs}").FontSize(11);
                    dir.Item().Text($"Emitido em {Data(d.EmitidoEm)}").FontSize(9).FontColor(Colors.Grey.Darken1);
                });
            });

            col.Item().PaddingTop(10).LineHorizontal(1).LineColor(Colors.Grey.Lighten1);
        });

    private static void Corpo(IContainer c, Dados d) =>
        c.Column(col =>
        {
            col.Spacing(14);

            col.Item().Row(r =>
            {
                r.RelativeItem().Element(e => Bloco(e, "Cliente", d.ClienteNome));
                r.RelativeItem().Element(e => Bloco(e, "Veículo", Veiculo(d)));
            });

            col.Item().Element(e => Tabela(e, d));

            if (!string.IsNullOrWhiteSpace(d.Observacoes))
                col.Item().Element(e => Bloco(e, "Observações", d.Observacoes!));

            if (d.Estimativa)
                col.Item().Background(Colors.Amber.Lighten4).Padding(8).Text(
                    "Estimativa sujeita a avaliação do veículo. O valor final pode mudar depois que o carro for examinado.")
                    .FontSize(9);
        });

    private static void Tabela(IContainer c, Dados d) =>
        c.Column(col =>
        {
            col.Item().Table(t =>
            {
                t.ColumnsDefinition(cols =>
                {
                    cols.ConstantColumn(22);     // número
                    cols.RelativeColumn();       // descrição
                    cols.ConstantColumn(44);     // quantidade
                    cols.ConstantColumn(86);     // valor
                });

                t.Header(h =>
                {
                    h.Cell().Element(Cabecalhada).Text("#");
                    h.Cell().Element(Cabecalhada).Text("Item");
                    h.Cell().Element(Cabecalhada).AlignRight().Text("Qtd");
                    h.Cell().Element(Cabecalhada).AlignRight().Text("Valor");
                });

                for (var i = 0; i < d.Itens.Count; i++)
                {
                    var item = d.Itens[i];
                    t.Cell().Element(Celula).Text((i + 1).ToString(PtBr));
                    t.Cell().Element(Celula).Column(linha =>
                    {
                        linha.Item().Text(item.Descricao);
                        var marcas = string.Join(" · ", new[] { item.Urgencia, item.Decidido }
                            .Where(x => !string.IsNullOrWhiteSpace(x)));
                        if (marcas.Length > 0)
                            linha.Item().Text(marcas).FontSize(8).FontColor(Colors.Grey.Darken1);
                    });
                    t.Cell().Element(Celula).AlignRight().Text(Numero(item.Quantidade));
                    t.Cell().Element(Celula).AlignRight().Text(Dinheiro(item.Total));
                }
            });

            col.Item().PaddingTop(10).Row(r =>
            {
                r.RelativeItem();
                r.ConstantItem(220).Background(Colors.Grey.Lighten4).Padding(10).Row(total =>
                {
                    total.RelativeItem().Text("Total").SemiBold();
                    total.AutoItem().Text(Dinheiro(d.Total)).FontSize(13).SemiBold();
                });
            });
        });

    private static void Rodape(IContainer c, Dados d) =>
        c.Column(col =>
        {
            col.Item().PaddingBottom(6).LineHorizontal(1).LineColor(Colors.Grey.Lighten1);

            if (d.ValidoAte is { } ate)
                col.Item().Text($"Válido até {Data(ate)}.").FontSize(9);

            if (!string.IsNullOrWhiteSpace(d.ComoAprovar))
                col.Item().PaddingTop(2).Text(d.ComoAprovar!).FontSize(9);

            col.Item().PaddingTop(6).Row(r =>
            {
                r.RelativeItem().Text("Documento gerado pelo sistema da oficina.")
                    .FontSize(8).FontColor(Colors.Grey.Darken1);
                r.AutoItem().Text(t =>
                {
                    t.DefaultTextStyle(x => x.FontSize(8).FontColor(Colors.Grey.Darken1));
                    t.CurrentPageNumber();
                    t.Span(" / ");
                    t.TotalPages();
                });
            });
        });

    private static void Bloco(IContainer c, string titulo, string valor) =>
        c.Column(col =>
        {
            col.Item().Text(titulo.ToUpperInvariant()).FontSize(8).SemiBold().FontColor(Colors.Grey.Darken1);
            col.Item().Text(valor);
        });

    private static IContainer Cabecalhada(IContainer c) =>
        c.Background(Colors.Grey.Lighten3).PaddingVertical(5).PaddingHorizontal(6).DefaultTextStyle(t => t.SemiBold().FontSize(9));

    private static IContainer Celula(IContainer c) =>
        c.BorderBottom(1).BorderColor(Colors.Grey.Lighten2).PaddingVertical(6).PaddingHorizontal(6);

    private static string Veiculo(Dados d)
    {
        var partes = new List<string>();
        if (!string.IsNullOrWhiteSpace(d.VeiculoDescricao)) partes.Add(d.VeiculoDescricao!);
        if (!string.IsNullOrWhiteSpace(d.VeiculoPlaca)) partes.Add(d.VeiculoPlaca!);
        if (d.VeiculoKm is { } km) partes.Add($"{km.ToString("N0", PtBr)} km");
        return partes.Count == 0 ? "—" : string.Join(" · ", partes);
    }

    private static string Data(DateTime d) => d.ToString("dd/MM/yyyy", PtBr);

    private static string Numero(decimal v) =>
        v == Math.Truncate(v) ? v.ToString("0", PtBr) : v.ToString("0.##", PtBr);

    /// <summary>Espaço COMUM depois de "R$" — o mesmo cuidado do renderizador de mensagem.</summary>
    private static string Dinheiro(decimal v) => $"R$ {v.ToString("N2", PtBr)}";
}
