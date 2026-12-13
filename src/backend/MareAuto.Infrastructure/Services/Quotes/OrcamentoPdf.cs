using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace MareAuto.Infrastructure.Services.Quotes;

/// <summary>
/// O orçamento em PDF (ORC-13) — o DOCUMENTO que acompanha a mensagem.
///
/// Divisão de papéis, e ela é deliberada: a mensagem é o que o cliente lê no semáforo, o link é
/// onde ele DECIDE (item a item, com prova), e o PDF é o que ele arquiva, encaminha e, se precisar,
/// leva a um terceiro. Cliente pessoa jurídica precisa de arquivo para anexar no financeiro dele;
/// um link não serve para isso, e uma conversa de WhatsApp menos ainda.
///
/// <para>
/// <b>Por que ele tem documento, endereço e preço unitário</b> (reescrito em 13/12/2026, a pedido
/// do dono: "todos dados para ser um orçamento LEGAL"). O art. 40 do Código de Defesa do Consumidor
/// obriga o fornecedor de serviço a entregar orçamento prévio DISCRIMINANDO mão de obra, materiais,
/// condições de pagamento, datas e validade — e o vincula aos termos por 10 dias. A versão anterior
/// deste documento trazia só descrição, quantidade e total: não dava para separar peça de serviço,
/// não dizia de quem para quem, e não tinha preço unitário. Servia de resumo, não de orçamento.
/// </para>
///
/// <para>
/// Por que PDF gerado aqui e não o HTML de impressão: o HTML de <c>/os/{id}/imprimir</c> continua
/// sendo o caminho de IMPRIMIR na oficina, e é a OS inteira (check-in, fotos, garantias, termo).
/// Este é um documento curto e de um assunto só — o orçamento —, e precisa existir como ARQUIVO
/// para a uazapi poder buscá-lo e entregar no WhatsApp. Navegador não gera arquivo no servidor.
/// </para>
///
/// <b>Licença</b>: QuestPDF Community, gratuita para empresa com faturamento anual abaixo de
/// US$ 1 milhão. O registro é feito uma vez, no construtor estático.
/// </summary>
public static class OrcamentoPdf
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>
    /// A cor-marca do Maré Auto (<c>--color-brand-600</c> de <c>globals.css</c>). Escrita aqui como
    /// literal de propósito: o PDF não tem CSS, e deixar a cor "parecida" com a do app é como se
    /// perde a identidade entre a tela e o papel.
    /// </summary>
    private const string Marca = "#0E7490";
    private const string MarcaEscura = "#155E75";
    private const string MarcaClara = "#ECFEFF";

    static OrcamentoPdf() => QuestPDF.Settings.License = LicenseType.Community;

    /// <summary>Tudo que o documento mostra, já resolvido por quem chama.</summary>
    /// <param name="OficinaRazaoSocial">
    /// A razão social, quando difere do nome fantasia. Num orçamento é ela que identifica a
    /// empresa — o nome fantasia é o que o cliente reconhece, e os dois precisam aparecer.
    /// </param>
    /// <param name="ComoAprovar">
    /// A frase final com o link e, quando a aprovação por resposta estiver valendo (ORC-12), o
    /// "ou responda APROVO". Vem pronta porque quem sabe se o atalho vale é o módulo de envio.
    /// </param>
    public sealed record Dados(
        string OficinaNome,
        string? OficinaRazaoSocial,
        string? OficinaCnpj,
        string? OficinaTelefone,
        string? OficinaEmail,
        string? OficinaEndereco,
        int NumeroDaOs,
        int Versao,
        string ClienteNome,
        string? ClienteDocumento,
        string? ClienteTelefone,
        string? ClienteEmail,
        string? ClienteEndereco,
        string? VeiculoDescricao,
        string? VeiculoPlaca,
        string? VeiculoCor,
        string? VeiculoChassi,
        int? VeiculoKm,
        DateTime EmitidoEm,
        DateTime? ValidoAte,
        DateTime? PrazoPrometido,
        bool Estimativa,
        IReadOnlyList<Linha> Itens,
        Totais Totais,
        string? ComoAprovar,
        string? Observacoes);

    /// <param name="Tipo">"Serviço", "Peça", "Taxa", "Terceiro" — é a discriminação que o CDC pede.</param>
    /// <param name="Decidido">Rótulo da decisão já tomada ("Aprovado", "Recusado"), ou vazio.</param>
    public sealed record Linha(
        string Descricao, string? Explicacao, string Tipo, decimal Quantidade,
        decimal PrecoUnitario, decimal Desconto, decimal Total, string? Urgencia, string? Decidido);

    /// <summary>A soma aberta por natureza. Mão de obra separada de material é exigência do art. 40.</summary>
    public sealed record Totais(
        decimal MaoDeObra, decimal Pecas, decimal Taxas, decimal Terceiros, decimal Desconto, decimal Total);

    public static byte[] Gerar(Dados d) =>
        Document.Create(doc => doc.Page(p =>
        {
            p.Size(PageSizes.A4);
            p.Margin(1.3f, Unit.Centimetre);
            // SEM `FontFamily`: a fonte padrão do QuestPDF (Lato) vem EMBUTIDA no pacote. Pedir
            // Calibri, Arial ou qualquer fonte de sistema estoura no contêiner, que não tem
            // fonte nenhuma instalada — e é no contêiner que a API roda.
            p.DefaultTextStyle(t => t.FontSize(9.5f).FontColor(Colors.Grey.Darken4));

            p.Header().Element(e => Cabecalho(e, d));
            p.Content().PaddingVertical(12).Element(e => Corpo(e, d));
            p.Footer().Element(e => Rodape(e, d));
        })).GeneratePdf();

    // ───────────────────────── cabeçalho ─────────────────────────

    private static void Cabecalho(IContainer c, Dados d) =>
        c.Column(col =>
        {
            // A faixa da marca. É o que faz o papel parecer da mesma casa que a tela — o app
            // inteiro é azul-petróleo, e um documento cinza ao lado dele parece de outro sistema.
            col.Item().Background(Marca).Padding(12).Row(r =>
            {
                r.RelativeItem().Column(esq =>
                {
                    esq.Item().Text(d.OficinaNome).FontSize(17).Bold().FontColor(Colors.White);

                    var identidade = Juntar(" · ",
                        d.OficinaRazaoSocial is { } rs && !rs.Equals(d.OficinaNome, StringComparison.OrdinalIgnoreCase) ? rs : null,
                        d.OficinaCnpj is { } cnpj ? $"CNPJ {cnpj}" : null);
                    if (identidade is not null)
                        esq.Item().PaddingTop(2).Text(identidade).FontSize(8.5f).FontColor(Colors.White);

                    var contato = Juntar(" · ", d.OficinaEndereco, d.OficinaTelefone, d.OficinaEmail);
                    if (contato is not null)
                        esq.Item().PaddingTop(1).Text(contato).FontSize(8.5f).FontColor(Colors.White);
                });

                r.ConstantItem(150).AlignRight().Column(dir =>
                {
                    // "Estimativa" não é "Orçamento": o cliente precisa saber, no título, que o
                    // valor pode mudar depois de o carro ser avaliado (ORC-05).
                    dir.Item().Text(d.Estimativa ? "ESTIMATIVA" : "ORÇAMENTO")
                        .FontSize(15).Bold().FontColor(Colors.White);
                    dir.Item().Text($"OS nº {d.NumeroDaOs}" + (d.Versao > 1 ? $" · versão {d.Versao}" : ""))
                        .FontSize(10).FontColor(Colors.White);
                    dir.Item().PaddingTop(2).Text(Data(d.EmitidoEm)).FontSize(8.5f).FontColor(Colors.White);
                });
            });
        });

    // ───────────────────────── corpo ─────────────────────────

    private static void Corpo(IContainer c, Dados d) =>
        c.Column(col =>
        {
            col.Spacing(12);

            col.Item().Row(r =>
            {
                r.RelativeItem().Element(e => Ficha(e, "Cliente", LinhasDoCliente(d)));
                r.ConstantItem(12);
                r.RelativeItem().Element(e => Ficha(e, "Veículo", LinhasDoVeiculo(d)));
            });

            col.Item().Element(e => Tabela(e, d));
            col.Item().Element(e => Fechamento(e, d));

            if (!string.IsNullOrWhiteSpace(d.Observacoes))
                col.Item().Element(e => Ficha(e, "Observações", [d.Observacoes!]));

            if (d.Estimativa)
                col.Item().Background(Colors.Amber.Lighten4).BorderLeft(3).BorderColor(Colors.Amber.Darken1)
                    .Padding(8).Text(
                        "Estimativa sujeita a avaliação do veículo. O valor final pode mudar depois que o carro for examinado.")
                    .FontSize(8.5f);
        });

    private static IReadOnlyList<string> LinhasDoCliente(Dados d)
    {
        var linhas = new List<string> { d.ClienteNome };
        if (d.ClienteDocumento is { } doc) linhas.Add(doc);
        var contato = Juntar(" · ", d.ClienteTelefone, d.ClienteEmail);
        if (contato is not null) linhas.Add(contato);
        if (d.ClienteEndereco is { } end) linhas.Add(end);
        return linhas;
    }

    private static IReadOnlyList<string> LinhasDoVeiculo(Dados d)
    {
        var linhas = new List<string>();
        var primeira = Juntar(" · ", d.VeiculoDescricao, d.VeiculoPlaca);
        linhas.Add(primeira ?? "—");

        var segunda = Juntar(" · ",
            d.VeiculoCor,
            d.VeiculoKm is { } km ? $"{km.ToString("N0", PtBr)} km" : null);
        if (segunda is not null) linhas.Add(segunda);

        if (d.VeiculoChassi is { } chassi) linhas.Add($"Chassi {chassi}");
        return linhas;
    }

    /// <summary>Bloco rotulado com uma ou mais linhas. O rótulo é pequeno e a marca o sublinha.</summary>
    private static void Ficha(IContainer c, string titulo, IReadOnlyList<string> linhas) =>
        c.Border(1).BorderColor(Colors.Grey.Lighten2).Padding(9).Column(col =>
        {
            col.Item().Text(titulo.ToUpperInvariant()).FontSize(7.5f).Bold().FontColor(Marca).LetterSpacing(0.08f);
            col.Item().PaddingTop(4);
            foreach (var linha in linhas)
                col.Item().Text(linha).FontSize(9.5f);
        });

    // ───────────────────────── tabela ─────────────────────────

    private static void Tabela(IContainer c, Dados d) =>
        c.Table(t =>
        {
            t.ColumnsDefinition(cols =>
            {
                cols.ConstantColumn(18);     // número
                cols.RelativeColumn();       // descrição
                cols.ConstantColumn(52);     // tipo
                cols.ConstantColumn(34);     // quantidade
                cols.ConstantColumn(62);     // unitário
                cols.ConstantColumn(62);     // total
            });

            t.Header(h =>
            {
                h.Cell().Element(Cabecalhada).Text("#");
                h.Cell().Element(Cabecalhada).Text("Discriminação");
                h.Cell().Element(Cabecalhada).Text("Tipo");
                h.Cell().Element(Cabecalhada).AlignRight().Text("Qtd");
                h.Cell().Element(Cabecalhada).AlignRight().Text("Unitário");
                h.Cell().Element(Cabecalhada).AlignRight().Text("Total");
            });

            for (var i = 0; i < d.Itens.Count; i++)
            {
                var item = d.Itens[i];
                t.Cell().Element(Celula).Text((i + 1).ToString(PtBr)).FontColor(Colors.Grey.Darken1);
                t.Cell().Element(Celula).Column(linha =>
                {
                    linha.Item().Text(item.Descricao).SemiBold();

                    // A explicação é o que o cliente usa para decidir, e é o que diferencia um
                    // orçamento de uma lista de preços. Entra abaixo do nome, em cinza.
                    if (!string.IsNullOrWhiteSpace(item.Explicacao))
                        linha.Item().Text(item.Explicacao!).FontSize(8).FontColor(Colors.Grey.Darken2);

                    var marcas = Juntar(" · ", item.Urgencia, item.Decidido);
                    if (marcas is not null)
                        linha.Item().PaddingTop(1).Text(marcas.ToUpperInvariant())
                            .FontSize(7).Bold().FontColor(Marca).LetterSpacing(0.06f);
                });
                t.Cell().Element(Celula).Text(item.Tipo).FontSize(8.5f).FontColor(Colors.Grey.Darken2);
                t.Cell().Element(Celula).AlignRight().Text(Numero(item.Quantidade));
                t.Cell().Element(Celula).AlignRight().Text(Dinheiro(item.PrecoUnitario)).FontColor(Colors.Grey.Darken2);
                t.Cell().Element(Celula).AlignRight().Text(Dinheiro(item.Total)).SemiBold();
            }
        });

    /// <summary>A soma aberta por natureza + o total destacado. É a parte que o cliente confere.</summary>
    private static void Fechamento(IContainer c, Dados d) =>
        c.Row(r =>
        {
            r.RelativeItem();
            r.ConstantItem(250).Column(col =>
            {
                Parcela(col, "Mão de obra", d.Totais.MaoDeObra);
                Parcela(col, "Peças e materiais", d.Totais.Pecas);
                Parcela(col, "Taxas", d.Totais.Taxas);
                Parcela(col, "Serviços de terceiros", d.Totais.Terceiros);
                Parcela(col, "Desconto", d.Totais.Desconto, negativo: true);

                col.Item().PaddingTop(4).Background(Marca).Padding(9).Row(total =>
                {
                    total.RelativeItem().Text("TOTAL").Bold().FontColor(Colors.White).FontSize(11);
                    total.AutoItem().Text(Dinheiro(d.Totais.Total)).Bold().FontColor(Colors.White).FontSize(13);
                });
            });
        });

    /// <summary>Uma parcela da soma. Zerada não aparece: linha "Taxas R$ 0,00" só gasta papel.</summary>
    private static void Parcela(ColumnDescriptor col, string rotulo, decimal valor, bool negativo = false)
    {
        if (valor == 0) return;
        col.Item().PaddingVertical(2).Row(r =>
        {
            r.RelativeItem().Text(rotulo).FontSize(9).FontColor(Colors.Grey.Darken2);
            r.AutoItem().Text((negativo ? "−" : string.Empty) + Dinheiro(Math.Abs(valor))).FontSize(9);
        });
    }

    // ───────────────────────── rodapé ─────────────────────────

    private static void Rodape(IContainer c, Dados d) =>
        c.Column(col =>
        {
            col.Item().PaddingBottom(7).LineHorizontal(1.5f).LineColor(Marca);

            var prazos = Juntar("  ·  ",
                d.ValidoAte is { } ate ? $"Válido até {Data(ate)}" : null,
                d.PrazoPrometido is { } prazo ? $"Previsão de entrega {Data(prazo)}" : null);
            if (prazos is not null)
                col.Item().Text(prazos).FontSize(9).SemiBold().FontColor(MarcaEscura);

            if (!string.IsNullOrWhiteSpace(d.ComoAprovar))
                col.Item().PaddingTop(3).Background(MarcaClara).Padding(7)
                    .Text(d.ComoAprovar!).FontSize(8.5f);

            // A nota legal. Não é enfeite: é o que transforma o papel em orçamento prévio no
            // sentido do art. 40 do CDC — discriminado, com validade e dependente de aprovação.
            col.Item().PaddingTop(5).Text(
                "Orçamento prévio discriminado, nos termos do art. 40 do Código de Defesa do Consumidor. "
                + "A execução depende da aprovação do cliente e os valores valem até a data indicada acima. "
                + "Serviços e peças não aprovados não serão executados nem cobrados.")
                .FontSize(7.5f).FontColor(Colors.Grey.Darken1);

            col.Item().PaddingTop(4).Row(r =>
            {
                r.RelativeItem().Text($"{d.OficinaNome} · documento gerado pelo sistema da oficina")
                    .FontSize(7.5f).FontColor(Colors.Grey.Darken1);
                r.AutoItem().Text(t =>
                {
                    t.DefaultTextStyle(x => x.FontSize(7.5f).FontColor(Colors.Grey.Darken1));
                    t.CurrentPageNumber();
                    t.Span(" / ");
                    t.TotalPages();
                });
            });
        });

    // ───────────────────────── peças soltas ─────────────────────────

    private static IContainer Cabecalhada(IContainer c) =>
        c.Background(MarcaClara).BorderBottom(1).BorderColor(Marca)
            .PaddingVertical(5).PaddingHorizontal(6)
            .DefaultTextStyle(t => t.Bold().FontSize(8).FontColor(MarcaEscura));

    private static IContainer Celula(IContainer c) =>
        c.BorderBottom(1).BorderColor(Colors.Grey.Lighten2).PaddingVertical(6).PaddingHorizontal(6);

    /// <summary>Junta o que existe; devolve <c>null</c> quando não sobrou nada — sem separador solto.</summary>
    private static string? Juntar(string separador, params string?[] partes)
    {
        var texto = string.Join(separador, partes.Where(p => !string.IsNullOrWhiteSpace(p)));
        return string.IsNullOrWhiteSpace(texto) ? null : texto;
    }

    private static string Data(DateTime d) => d.ToString("dd/MM/yyyy", PtBr);

    private static string Numero(decimal v) =>
        v == Math.Truncate(v) ? v.ToString("0", PtBr) : v.ToString("0.##", PtBr);

    /// <summary>Espaço COMUM depois de "R$" — o mesmo cuidado do renderizador de mensagem.</summary>
    private static string Dinheiro(decimal v) => $"R$ {v.ToString("N2", PtBr)}";
}
