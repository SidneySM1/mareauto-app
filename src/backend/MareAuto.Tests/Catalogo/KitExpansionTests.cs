using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Catalog;

namespace MareAuto.Tests.Catalogo;

/// <summary>
/// Kit explodido em itens (CAT-03): o orçamento insere o kit em um clique e recebe uma linha por
/// serviço/peça, com quantidade, preço unitário e total — nunca um item só "kit", para o cliente
/// poder aprovar parte dele.
/// </summary>
public sealed class KitExpansionTests : IDisposable
{
    private readonly CatalogoBanco _banco = new();
    private readonly Guid _kitId;

    public KitExpansionTests()
    {
        using var db = _banco.NovoSemTenant();

        var maoDeObra = new ServiceCatalogItem
        {
            TenantId = _banco.TenantId,
            Code = "OLEO-MOTOR",
            Name = "Troca de óleo do motor",
            Category = "Motor",
            StandardMinutes = 30,
            PriceType = PriceType.Fixed,
            Price = 80m,
            WarrantyDays = 90,
            WarrantyKm = 5000,
            MaintenanceTypeId = Guid.CreateVersion7(),
        };
        var correia = new ServiceCatalogItem
        {
            TenantId = _banco.TenantId,
            Code = "CORREIA-ACES",
            Name = "Troca da correia de acessórios",
            Category = "Motor",
            StandardMinutes = 60,
            PriceType = PriceType.Hourly,
        };
        var oleo = new Part { TenantId = _banco.TenantId, Sku = "OL-5W30", Name = "Óleo 5W-30 sintético", Unit = "L", SalePrice = 39.90m, CostPrice = 25m };
        var filtro = new Part { TenantId = _banco.TenantId, Sku = "FO-1234", Name = "Filtro de óleo", Unit = "UN", SalePrice = 28.90m };

        foreach (var s in new[] { maoDeObra, correia }) CatalogText.Atualizar(s);
        foreach (var p in new[] { oleo, filtro }) CatalogText.Atualizar(p);

        db.ServiceCatalogItems.AddRange(maoDeObra, correia);
        db.Parts.AddRange(oleo, filtro);

        var kit = new Kit { TenantId = _banco.TenantId, Code = "KIT-OLEO", Name = "Troca de óleo completa", IsActive = true };
        CatalogText.Atualizar(kit);
        kit.Items.Add(new KitItem { TenantId = _banco.TenantId, ServiceCatalogItemId = maoDeObra.Id, Quantity = 1m, SortOrder = 10 });
        kit.Items.Add(new KitItem { TenantId = _banco.TenantId, PartId = oleo.Id, Quantity = 4m, SortOrder = 20 });
        kit.Items.Add(new KitItem { TenantId = _banco.TenantId, PartId = filtro.Id, Quantity = 1m, SortOrder = 30 });
        kit.Items.Add(new KitItem { TenantId = _banco.TenantId, ServiceCatalogItemId = correia.Id, Quantity = 1m, SortOrder = 40 });
        db.Kits.Add(kit);
        _kitId = kit.Id;

        db.SaveChanges();
    }

    [Fact]
    public async Task Kit_expande_em_uma_linha_por_servico_e_peca()
    {
        using var db = _banco.Novo();
        var kit = await new CatalogSearchService(db).ExpandirKitAsync(_kitId);

        Assert.NotNull(kit);
        Assert.Equal(4, kit.Itens.Count);
        Assert.Equal(2, kit.Itens.Count(i => i.Tipo == CatalogKinds.Servico));
        Assert.Equal(2, kit.Itens.Count(i => i.Tipo == CatalogKinds.Peca));

        // Ordem do kit é respeitada (a tela do orçamento insere na mesma sequência).
        Assert.Equal(["OLEO-MOTOR", "OL-5W30", "FO-1234", "CORREIA-ACES"], kit.Itens.Select(i => i.Codigo).ToArray());
    }

    [Fact]
    public async Task Linha_de_peca_multiplica_quantidade_pelo_preco()
    {
        using var db = _banco.Novo();
        var kit = await new CatalogSearchService(db).ExpandirKitAsync(_kitId);

        var oleo = kit!.Itens.Single(i => i.Codigo == "OL-5W30");
        Assert.Equal(4m, oleo.Quantidade);
        Assert.Equal(39.90m, oleo.PrecoUnitario);
        Assert.Equal(159.60m, oleo.Total);
        Assert.Equal("L", oleo.Unidade);
        Assert.Equal(oleo.PecaId, kit.Itens.Single(i => i.Codigo == "OL-5W30").PecaId);
    }

    [Fact]
    public async Task Linha_de_servico_leva_minutos_garantia_e_tipo_de_manutencao()
    {
        using var db = _banco.Novo();
        var kit = await new CatalogSearchService(db).ExpandirKitAsync(_kitId);

        var maoDeObra = kit!.Itens.Single(i => i.Codigo == "OLEO-MOTOR");
        Assert.Equal(30, maoDeObra.Minutos);
        Assert.Equal(90, maoDeObra.GarantiaDias);
        Assert.Equal(5000, maoDeObra.GarantiaKm);
        Assert.NotNull(maoDeObra.MaintenanceTypeId);
        Assert.NotNull(maoDeObra.ServicoId);
        Assert.Null(maoDeObra.PecaId);
    }

    [Fact]
    public async Task Total_do_kit_soma_as_linhas_e_o_servico_por_hora_entra_calculado()
    {
        using var db = _banco.Novo();
        var kit = await new CatalogSearchService(db).ExpandirKitAsync(_kitId);

        // 80,00 (mão de obra) + 159,60 (4 L de óleo) + 28,90 (filtro) + 120,00 (1 h de correia) = 388,50
        Assert.Equal(388.50m, kit!.Total);
        Assert.Equal(90, kit.MinutosTotais);
    }

    [Fact]
    public async Task Kit_de_outra_oficina_nao_expande()
    {
        using var db = _banco.Novo(_banco.OutroTenantId);
        Assert.Null(await new CatalogSearchService(db).ExpandirKitAsync(_kitId));
    }

    public void Dispose() => _banco.Dispose();
}
