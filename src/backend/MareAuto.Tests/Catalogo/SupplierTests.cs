using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Services.Catalog;

namespace MareAuto.Tests.Catalogo;

/// <summary>
/// Fornecedores (CAT-06): vivem no catálogo e estão sempre disponíveis, com ou sem o módulo Estoque,
/// porque o item terceirizado do orçamento aponta para eles. Valida nome, documento, telefone e
/// duplicidade — fornecedor duplicado estraga o histórico de compras.
/// </summary>
public sealed class SupplierTests : IDisposable
{
    private readonly CatalogoBanco _banco = new();

    private static SupplierService.DadosFornecedor Dados(
        string? nome = "Auto Peças Maré",
        string? documento = null,
        string? telefone = null,
        string? email = null,
        string? contato = null,
        int? prazo = null,
        string? observacoes = null,
        bool? ativo = null) =>
        new(nome, documento, telefone, email, contato, prazo, observacoes, ativo);

    [Fact]
    public async Task Fornecedor_valido_e_gravado_com_telefone_normalizado()
    {
        using var db = _banco.Novo();
        var fornecedor = new Supplier();

        var validacao = await new SupplierService(db).AplicarAsync(
            fornecedor,
            Dados(telefone: "(85) 99999-0001", email: "VENDAS@Litoral.com.br", contato: "Juliana", prazo: 2),
            CancellationToken.None);

        Assert.True(validacao.Ok);
        Assert.Equal("Auto Peças Maré", fornecedor.Name);
        Assert.Equal("5585999990001", fornecedor.Phone);
        Assert.Equal("vendas@litoral.com.br", fornecedor.Email);
        Assert.Equal(2, fornecedor.LeadTimeDays);
        Assert.True(fornecedor.IsActive);

        // SearchText sem acento: achar "mare" digitando sem o acento (mesma busca do catálogo).
        Assert.Contains("auto pecas mare", fornecedor.SearchText);

        db.Suppliers.Add(fornecedor);
        await db.SaveChangesAsync();
        Assert.True(await new SupplierService(db).ExisteAsync(fornecedor.Id, exigirAtivo: true, CancellationToken.None));
    }

    [Fact]
    public async Task Nome_e_obrigatorio()
    {
        using var db = _banco.Novo();
        var validacao = await new SupplierService(db).AplicarAsync(new Supplier(), Dados(nome: " "), CancellationToken.None);

        Assert.False(validacao.Ok);
        Assert.Contains("nome", validacao.Fields.Keys);
    }

    [Theory]
    [InlineData("11111111111")]
    [InlineData("12345678901234")]
    [InlineData("123")]
    public async Task Documento_invalido_e_recusado_com_mensagem_em_portugues(string documento)
    {
        using var db = _banco.Novo();
        var validacao = await new SupplierService(db).AplicarAsync(new Supplier(), Dados(documento: documento), CancellationToken.None);

        Assert.False(validacao.Ok);
        Assert.Contains("CPF ou CNPJ", validacao.Fields["documento"]);
    }

    [Fact]
    public async Task Documento_em_branco_e_aceito()
    {
        using var db = _banco.Novo();
        var fornecedor = new Supplier();
        var validacao = await new SupplierService(db).AplicarAsync(fornecedor, Dados(documento: "   "), CancellationToken.None);

        Assert.True(validacao.Ok);
        Assert.Null(fornecedor.Document);
    }

    [Fact]
    public async Task Documento_repetido_na_mesma_oficina_e_recusado()
    {
        const string cnpj = "19.131.243/0001-97"; // CNPJ válido (dígitos conferidos)
        using var db = _banco.Novo();
        var servico = new SupplierService(db);

        var primeiro = new Supplier { TenantId = _banco.TenantId };
        Assert.True((await servico.AplicarAsync(primeiro, Dados(documento: cnpj), CancellationToken.None)).Ok);
        db.Suppliers.Add(primeiro);
        await db.SaveChangesAsync();

        var segundo = new Supplier { TenantId = _banco.TenantId };
        var validacao = await servico.AplicarAsync(segundo, Dados(nome: "Outro", documento: cnpj), CancellationToken.None);

        Assert.False(validacao.Ok);
        Assert.Equal("Já existe um fornecedor com este CPF/CNPJ.", validacao.Fields["documento"]);
    }

    [Fact]
    public async Task Mesmo_documento_em_outra_oficina_e_permitido()
    {
        const string cnpj = "19131243000197";

        using (var db = _banco.Novo())
        {
            var fornecedor = new Supplier { TenantId = _banco.TenantId };
            Assert.True((await new SupplierService(db).AplicarAsync(fornecedor, Dados(documento: cnpj), CancellationToken.None)).Ok);
            db.Suppliers.Add(fornecedor);
            await db.SaveChangesAsync();
        }

        using var outra = _banco.Novo(_banco.OutroTenantId);
        var daOutra = new Supplier { TenantId = _banco.OutroTenantId };
        var validacao = await new SupplierService(outra).AplicarAsync(daOutra, Dados(documento: cnpj), CancellationToken.None);

        Assert.True(validacao.Ok);
    }

    [Fact]
    public async Task Telefone_invalido_e_prazo_fora_da_faixa_sao_recusados()
    {
        using var db = _banco.Novo();
        var validacao = await new SupplierService(db).AplicarAsync(
            new Supplier(), Dados(telefone: "123", prazo: 9999), CancellationToken.None);

        Assert.False(validacao.Ok);
        Assert.Contains("telefone", validacao.Fields.Keys);
        Assert.Contains("prazoEntregaDias", validacao.Fields.Keys);
    }

    [Fact]
    public async Task Peca_aponta_para_o_fornecedor_preferido()
    {
        using var db = _banco.Novo();
        var fornecedor = new Supplier { TenantId = _banco.TenantId, Name = "Auto Peças Maré", IsActive = true };
        CatalogText.Atualizar(fornecedor);
        db.Suppliers.Add(fornecedor);

        var peca = new Part
        {
            TenantId = _banco.TenantId,
            Sku = "FO-1234",
            Name = "Filtro de óleo",
            Unit = "UN",
            SalePrice = 28.90m,
            PreferredSupplierId = fornecedor.Id,
        };
        CatalogText.Atualizar(peca);
        db.Parts.Add(peca);
        await db.SaveChangesAsync();

        using var conferencia = _banco.Novo();
        var nomes = await new SupplierService(conferencia).NomesAsync([fornecedor.Id], CancellationToken.None);
        Assert.Equal("Auto Peças Maré", nomes[fornecedor.Id]);
    }

    public void Dispose() => _banco.Dispose();
}
