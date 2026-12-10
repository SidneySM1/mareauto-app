using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Quotes;

namespace MareAuto.Tests.Orcamento;

/// <summary>
/// ORC-12 — o carimbo do que foi ENVIADO.
///
/// É a trava que torna "responda APROVO" defensável. O roteiro de erro que ela existe para impedir
/// é banal: a oficina manda dois itens, o cliente lê no semáforo, e enquanto ele digita alguém
/// acrescenta um terceiro de R$ 900. Sem o carimbo, o APROVO que chega depois aprova os três.
/// </summary>
public class ConteudoDoOrcamentoTests
{
    private static Quote Orcamento(int versao = 1) =>
        new() { Id = Guid.Parse("01a20000-0000-7000-8000-000000000001"), Version = versao };

    private static QuoteItem Item(Guid id, string descricao, decimal total,
        decimal quantidade = 1m, QuoteItemType tipo = QuoteItemType.Labor,
        ApprovalStatus status = ApprovalStatus.Pending) =>
        new() { Id = id, Description = descricao, Total = total, Quantity = quantidade, Type = tipo, ApprovalStatus = status };

    private static readonly Guid A = Guid.Parse("01a20000-0000-7000-8000-00000000000a");
    private static readonly Guid B = Guid.Parse("01a20000-0000-7000-8000-00000000000b");

    [Fact]
    public void O_mesmo_conteudo_da_sempre_o_mesmo_hash()
    {
        var q = Orcamento();
        var um = ConteudoDoOrcamento.Hash(q, [Item(A, "Pastilhas", 420m), Item(B, "Óleo", 310m)]);
        var dois = ConteudoDoOrcamento.Hash(q, [Item(A, "Pastilhas", 420m), Item(B, "Óleo", 310m)]);

        Assert.Equal(um, dois);
    }

    [Fact]
    public void A_ordem_em_que_os_itens_vem_do_banco_nao_muda_o_hash()
    {
        // A ordem de leitura não é promessa de ninguém: se ela mudasse o hash, o APROVO legítimo
        // seria recusado de vez em quando, sem razão aparente.
        var q = Orcamento();
        var direta = ConteudoDoOrcamento.Hash(q, [Item(A, "Pastilhas", 420m), Item(B, "Óleo", 310m)]);
        var invertida = ConteudoDoOrcamento.Hash(q, [Item(B, "Óleo", 310m), Item(A, "Pastilhas", 420m)]);

        Assert.Equal(direta, invertida);
    }

    [Fact]
    public void A_decisao_do_cliente_nao_muda_o_hash()
    {
        // O `ApprovalStatus` muda JUSTAMENTE quando o cliente decide. Se entrasse no hash, ele
        // nunca fecharia no momento de aprovar.
        var q = Orcamento();
        var antes = ConteudoDoOrcamento.Hash(q, [Item(A, "Pastilhas", 420m)]);
        var depois = ConteudoDoOrcamento.Hash(q, [Item(A, "Pastilhas", 420m, status: ApprovalStatus.Approved)]);

        Assert.Equal(antes, depois);
    }

    [Theory]
    [InlineData("preço")]
    [InlineData("descrição")]
    [InlineData("quantidade")]
    [InlineData("item novo")]
    [InlineData("item removido")]
    [InlineData("desconto")]
    [InlineData("versão")]
    public void Qualquer_mudanca_no_que_o_cliente_le_muda_o_hash(string oQueMudou)
    {
        var q = Orcamento();
        QuoteItem[] original = [Item(A, "Pastilhas", 420m), Item(B, "Óleo", 310m)];
        var antes = ConteudoDoOrcamento.Hash(q, original);

        var (quote, depoisItens) = oQueMudou switch
        {
            "preço" => (q, (QuoteItem[])[Item(A, "Pastilhas", 900m), Item(B, "Óleo", 310m)]),
            "descrição" => (q, [Item(A, "Pastilhas cerâmicas", 420m), Item(B, "Óleo", 310m)]),
            "quantidade" => (q, [Item(A, "Pastilhas", 420m, quantidade: 2m), Item(B, "Óleo", 310m)]),
            "item novo" => (q, [.. original, Item(Guid.CreateVersion7(), "Rolamento", 900m)]),
            "item removido" => (q, [Item(A, "Pastilhas", 420m)]),
            "desconto" => (q, [.. original, Item(Guid.CreateVersion7(), "Desconto", -50m, tipo: QuoteItemType.Discount)]),
            _ => (Orcamento(versao: 2), original),
        };

        Assert.NotEqual(antes, ConteudoDoOrcamento.Hash(quote, depoisItens));
    }

    [Fact]
    public void Orcamentos_diferentes_nao_colidem()
    {
        var a = new Quote { Id = Guid.CreateVersion7(), Version = 1 };
        var b = new Quote { Id = Guid.CreateVersion7(), Version = 1 };

        Assert.NotEqual(
            ConteudoDoOrcamento.Hash(a, [Item(A, "Pastilhas", 420m)]),
            ConteudoDoOrcamento.Hash(b, [Item(A, "Pastilhas", 420m)]));
    }

    [Fact]
    public void O_hash_cabe_na_coluna()
    {
        // `Quote.SentContentHash` é varchar(64); SHA-256 em hex minúsculo dá exatamente 64.
        var hash = ConteudoDoOrcamento.Hash(Orcamento(), [Item(A, "Pastilhas", 420m)]);

        Assert.Equal(64, hash.Length);
        Assert.Matches("^[0-9a-f]{64}$", hash);
    }
}
