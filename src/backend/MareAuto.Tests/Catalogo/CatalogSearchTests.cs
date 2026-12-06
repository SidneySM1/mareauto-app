using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Catalog;

namespace MareAuto.Tests.Catalogo;

/// <summary>
/// Busca unificada do catálogo (CAT-04): sem acento, por nome, código e sinônimo, nos três tipos,
/// ordenada por uso — é o que faz o orçamento inserir item rápido.
/// </summary>
public sealed class CatalogSearchTests : IDisposable
{
    private readonly CatalogoBanco _banco = new();

    public CatalogSearchTests()
    {
        using var db = _banco.NovoSemTenant();
        db.ServiceCatalogItems.Add(Servico(_banco.TenantId, "OLEO-MOTOR", "Troca de óleo do motor", 80m, 30, uso: 40, ["lubrificacao"]));
        db.ServiceCatalogItems.Add(Servico(_banco.TenantId, "CORREIA-DENT", "Troca da correia dentada", 0m, 240, uso: 3, ["correia de distribuição"], PriceType.Hourly));
        db.ServiceCatalogItems.Add(Servico(_banco.TenantId, "ALINHAMENTO", "Alinhamento de direção", 80m, 30, uso: 10));
        db.ServiceCatalogItems.Add(Servico(_banco.TenantId, "INATIVO", "Serviço antigo de óleo", 10m, 10, uso: 99, ativo: false));
        // Oficina vizinha: nada dela pode aparecer na busca.
        db.ServiceCatalogItems.Add(Servico(_banco.OutroTenantId, "OLEO-MOTOR", "Óleo da outra oficina", 999m, 30, uso: 999));

        db.Parts.Add(Peca(_banco.TenantId, "FO-1234", "Filtro de óleo Tecfil", 28.90m, uso: 25, fabricante: "Tecfil", aplicacao: "Gol 1.0 2015"));
        db.Parts.Add(Peca(_banco.TenantId, "PAST-9", "Pastilha de freio dianteira", 149.90m, uso: 7, fabricante: "Cobreq"));

        var kit = new Kit { TenantId = _banco.TenantId, Code = "KIT-OLEO", Name = "Troca de óleo completa", IsActive = true };
        CatalogText.Atualizar(kit);
        db.Kits.Add(kit);

        db.SaveChanges();
    }

    private static ServiceCatalogItem Servico(Guid tenantId, string codigo, string nome, decimal preco, int minutos,
        int uso = 0, string[]? sinonimos = null, PriceType tipo = PriceType.Fixed, bool ativo = true)
    {
        var s = new ServiceCatalogItem
        {
            TenantId = tenantId,
            Code = codigo,
            Name = nome,
            Category = "Motor",
            StandardMinutes = minutos,
            PriceType = tipo,
            Price = preco,
            Synonyms = sinonimos ?? [],
            UsageCount = uso,
            IsActive = ativo,
        };
        CatalogText.Atualizar(s);
        return s;
    }

    private static Part Peca(Guid tenantId, string sku, string nome, decimal preco, int uso = 0,
        string? fabricante = null, string? aplicacao = null)
    {
        var p = new Part
        {
            TenantId = tenantId,
            Sku = sku,
            Name = nome,
            Unit = "UN",
            SalePrice = preco,
            CostPrice = 10m,
            Manufacturer = fabricante,
            Application = aplicacao,
            UsageCount = uso,
            StockQuantity = 5m,
            IsActive = true,
        };
        CatalogText.Atualizar(p);
        return p;
    }

    private static CatalogSearchService Buscador(AppDbContext db) => new(db);

    [Theory]
    [InlineData("oleo")]
    [InlineData("óleo")]
    [InlineData("ÓLEO")]
    [InlineData("Oleo")]
    public async Task Busca_acha_com_e_sem_acento(string termo)
    {
        using var db = _banco.Novo();
        var hits = await Buscador(db).BuscarAsync(termo, null, 20);

        Assert.Contains(hits, h => h.Codigo == "OLEO-MOTOR");
        Assert.Contains(hits, h => h.Codigo == "FO-1234");
    }

    [Fact]
    public async Task Busca_acha_por_codigo_e_por_sinonimo_sem_acento()
    {
        using var db = _banco.Novo();
        var buscador = Buscador(db);

        var porCodigo = await buscador.BuscarAsync("fo-1234", null, 20);
        Assert.Contains(porCodigo, h => h.Nome.Contains("Filtro de óleo"));

        // Sinônimo gravado COM acento é achado digitando SEM acento (e vice-versa).
        var porSinonimo = await buscador.BuscarAsync("distribuicao", null, 20);
        Assert.Contains(porSinonimo, h => h.Codigo == "CORREIA-DENT");

        var porAplicacao = await buscador.BuscarAsync("gol 1.0", null, 20);
        Assert.Contains(porAplicacao, h => h.Codigo == "FO-1234");
    }

    [Fact]
    public async Task Busca_respeita_tipos_pedidos()
    {
        using var db = _banco.Novo();

        var soPecas = await Buscador(db).BuscarAsync("oleo", [CatalogKinds.Peca], 20);
        Assert.All(soPecas, h => Assert.Equal(CatalogKinds.Peca, h.Tipo));

        var soKits = await Buscador(db).BuscarAsync("oleo", [CatalogKinds.Kit], 20);
        Assert.All(soKits, h => Assert.Equal(CatalogKinds.Kit, h.Tipo));
        Assert.Contains(soKits, h => h.Codigo == "KIT-OLEO");
    }

    [Fact]
    public async Task Busca_ordena_pelo_mais_usado_e_ignora_inativo()
    {
        using var db = _banco.Novo();
        var hits = await Buscador(db).BuscarAsync(null, [CatalogKinds.Servico], 20);

        Assert.DoesNotContain(hits, h => h.Codigo == "INATIVO");
        Assert.Equal("OLEO-MOTOR", hits[0].Codigo);
        Assert.Equal("ALINHAMENTO", hits[1].Codigo);
    }

    [Fact]
    public async Task Busca_nao_vaza_catalogo_de_outra_oficina()
    {
        using var db = _banco.Novo();
        var hits = await Buscador(db).BuscarAsync("oleo", null, 20);

        Assert.DoesNotContain(hits, h => h.Nome.Contains("outra oficina"));
    }

    [Fact]
    public async Task Busca_devolve_preco_por_hora_calculado_e_saldo_da_peca()
    {
        using var db = _banco.Novo();
        var hits = await Buscador(db).BuscarAsync("correia", null, 20);
        var correia = Assert.Single(hits);

        // 240 min a R$ 120/h = R$ 480,00 (valor-hora da oficina, item sem valor próprio).
        Assert.Equal(480m, correia.Preco);
        Assert.Equal(240, correia.Minutos);

        var pecas = await Buscador(db).BuscarAsync("pastilha", null, 20);
        Assert.Equal(5m, Assert.Single(pecas).Saldo);
    }

    [Fact]
    public async Task ContarUso_soma_um_no_item_escolhido()
    {
        using var db = _banco.Novo();
        var servico = db.ServiceCatalogItems.First(s => s.Code == "ALINHAMENTO");
        var peca = db.Parts.First(p => p.Sku == "PAST-9");

        await Buscador(db).ContarUsoAsync([servico.Id], [peca.Id]);
        await db.SaveChangesAsync();

        using var conferencia = _banco.Novo();
        Assert.Equal(11, conferencia.ServiceCatalogItems.First(s => s.Code == "ALINHAMENTO").UsageCount);
        Assert.Equal(8, conferencia.Parts.First(p => p.Sku == "PAST-9").UsageCount);
    }

    public void Dispose() => _banco.Dispose();
}
