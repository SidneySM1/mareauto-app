using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Quotes;

namespace MareAuto.Tests.Orcamento;

/// <summary>
/// ORC-11 — a lista de itens dentro da mensagem de WhatsApp.
///
/// Ela existe para o cliente poder decidir SEM abrir o link. Isso só é verdade se a lista for
/// honesta: mostrar o que ele tem de decidir, fechar a conta com o total e nunca cortar uma linha
/// no meio — "3. Pastilhas de fr" é pior que não mandar lista nenhuma.
/// </summary>
public class ItensParaMensagemTests
{
    private static QuoteItem Item(string descricao, decimal total,
        ApprovalStatus status = ApprovalStatus.Pending, QuoteItemType tipo = QuoteItemType.Labor,
        decimal quantidade = 1m) => new()
        {
            Description = descricao,
            Total = total,
            Quantity = quantidade,
            ApprovalStatus = status,
            Type = tipo,
        };

    [Fact]
    public void Numera_os_itens_e_mostra_o_valor_de_cada_um()
    {
        var texto = ItensParaMensagem.Montar([
            Item("Pastilhas de freio dianteiras", 420m),
            Item("Troca de óleo e filtro", 310m),
        ]);

        Assert.Equal(
            "1. Pastilhas de freio dianteiras — R$ 420,00\n" +
            "2. Troca de óleo e filtro — R$ 310,00",
            texto);
    }

    [Fact]
    public void Quantidade_so_aparece_quando_nao_e_um()
    {
        var texto = ItensParaMensagem.Montar([
            Item("Filtro de óleo", 62m, quantidade: 2m),
            Item("Óleo 5W30", 180m, quantidade: 4.5m),
            Item("Alinhamento", 120m),
        ]);

        Assert.Contains("2× Filtro de óleo", texto);
        // Sem zeros à toa: "4,5×" e não "4,50×".
        Assert.Contains("4,5× Óleo 5W30", texto);
        Assert.Contains("3. Alinhamento — R$ 120,00", texto);
        Assert.DoesNotContain("1× Alinhamento", texto);
    }

    [Fact]
    public void So_entra_o_que_o_cliente_ainda_tem_de_decidir()
    {
        // Num round de autorização adicional a mensagem trata do que é NOVO. Repetir o que ele
        // aprovou semana passada faria ele reler — e duvidar do que já tinha decidido.
        var texto = ItensParaMensagem.Montar([
            Item("Já aprovado", 100m, ApprovalStatus.Approved),
            Item("Já recusado", 200m, ApprovalStatus.Rejected),
            Item("Adiado", 300m, ApprovalStatus.Deferred),
            Item("Rolamento dianteiro", 420m),
        ]);

        Assert.Equal("1. Rolamento dianteiro — R$ 420,00", texto);
    }

    [Fact]
    public void Sem_nada_a_decidir_devolve_vazio_para_o_bloco_sumir()
    {
        // String vazia é FALSA para o `{{#orcamento.itens}}`: o trecho inteiro do template some,
        // em vez de deixar duas linhas em branco no meio da mensagem.
        Assert.Equal(string.Empty, ItensParaMensagem.Montar([]));
        Assert.Equal(string.Empty, ItensParaMensagem.Montar([Item("Aprovado", 100m, ApprovalStatus.Approved)]));
    }

    [Fact]
    public void Desconto_aparece_para_a_conta_fechar_com_o_total()
    {
        // O desconto é linha própria (RN-13) e não se decide. Sem ele, o cliente soma 730 e lê um
        // total de 680 logo abaixo — e liga para perguntar.
        var texto = ItensParaMensagem.Montar([
            Item("Pastilhas", 420m),
            Item("Óleo", 310m),
            Item("Desconto de cliente antigo", -50m, tipo: QuoteItemType.Discount),
        ]);

        Assert.Contains("Desconto — −R$ 50,00", texto);
        // E não entra na numeração: não é item a decidir.
        Assert.DoesNotContain("3. Desconto", texto);
    }

    [Fact]
    public void Lista_longa_para_numa_linha_inteira_e_diz_quantos_faltam()
    {
        var itens = Enumerable.Range(1, 12).Select(i => Item($"Serviço {i}", 100m)).ToList();

        var texto = ItensParaMensagem.Montar(itens, maximoDeLinhas: 8);

        Assert.Contains("8. Serviço 8 — R$ 100,00", texto);
        Assert.DoesNotContain("9. Serviço 9", texto);
        Assert.Contains("+ mais 4 itens no link", texto);
        // Nenhuma linha cortada no meio: toda linha de item termina com o valor.
        foreach (var linha in texto.Split('\n').Where(l => l.Length > 0 && char.IsDigit(l[0])))
            Assert.Matches(@"R\$ [\d.,]+$", linha);
    }

    [Fact]
    public void Um_item_sobrando_fala_no_singular()
    {
        var itens = Enumerable.Range(1, 9).Select(i => Item($"Serviço {i}", 100m)).ToList();

        Assert.Contains("+ mais 1 item no link", ItensParaMensagem.Montar(itens, maximoDeLinhas: 8));
    }

    [Fact]
    public void A_lista_cabe_na_mensagem_mesmo_com_descricao_enorme()
    {
        // O limite de 1000 caracteres é da mensagem INTEIRA; a lista é só uma parte dela. O que se
        // garante aqui é que a lista sozinha não come o orçamento todo de caracteres.
        var itens = Enumerable.Range(1, 30)
            .Select(i => Item($"Serviço {i} com descrição bem longa de catálogo de oficina", 1234.56m))
            .ToList();

        var texto = ItensParaMensagem.Montar(itens);

        Assert.True(texto.Length < 700, $"lista com {texto.Length} caracteres não deixa espaço para o resto");
    }

    [Fact]
    public void Quebra_de_linha_e_sempre_LF()
    {
        // `AppendLine` usaria CRLF no Windows e LF no contêiner: a mesma mensagem sairia diferente
        // conforme onde o processo roda.
        var texto = ItensParaMensagem.Montar([Item("A", 1m), Item("B", 2m)]);

        Assert.DoesNotContain("\r", texto);
        Assert.Contains("\n", texto);
    }
}
