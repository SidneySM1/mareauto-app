using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Catalog;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Catalogo;

/// <summary>
/// Reajuste em lote (CAT-05): prévia não mexe em nada, aplicação mexe; serviço por hora reajusta o
/// valor-hora (não o preço derivado) e peça mantém o markup coerente com o novo preço.
/// </summary>
public sealed class PriceAdjustTests : IDisposable
{
    private readonly CatalogoBanco _banco = new();

    public PriceAdjustTests()
    {
        using var db = _banco.NovoSemTenant();

        var fixo = new ServiceCatalogItem
        {
            TenantId = _banco.TenantId, Code = "ALINHAMENTO", Name = "Alinhamento", Category = "Suspensão",
            StandardMinutes = 30, PriceType = PriceType.Fixed, Price = 100m, IsActive = true,
        };
        var porHora = new ServiceCatalogItem
        {
            TenantId = _banco.TenantId, Code = "CORREIA-DENT", Name = "Correia dentada", Category = "Motor",
            StandardMinutes = 240, PriceType = PriceType.Hourly, HourlyRate = 120m, Price = 480m, IsActive = true,
        };
        var inativo = new ServiceCatalogItem
        {
            TenantId = _banco.TenantId, Code = "ANTIGO", Name = "Serviço antigo", Category = "Motor",
            StandardMinutes = 10, PriceType = PriceType.Fixed, Price = 50m, IsActive = false,
        };
        foreach (var s in new[] { fixo, porHora, inativo }) CatalogText.Atualizar(s);
        db.ServiceCatalogItems.AddRange(fixo, porHora, inativo);

        var peca = new Part
        {
            TenantId = _banco.TenantId, Sku = "FO-1234", Name = "Filtro de óleo", Unit = "UN",
            CostPrice = 50m, SalePrice = 100m, MarkupPercent = 100m, IsActive = true,
        };
        CatalogText.Atualizar(peca);
        db.Parts.Add(peca);

        db.SaveChanges();
    }

    [Fact]
    public async Task Previa_mostra_antes_e_depois_sem_gravar()
    {
        using var db = _banco.Novo();
        var resultado = await new PriceAdjustService(db)
            .ReajustarAsync(PriceAdjustTargets.Servicos, 10m, null, previa: true, apenasAtivos: true, CancellationToken.None);

        var alinhamento = resultado.Itens.Single(i => i.Codigo == "ALINHAMENTO");
        Assert.Equal(100m, alinhamento.PrecoAntes);
        Assert.Equal(110m, alinhamento.PrecoDepois);
        Assert.True(resultado.Previa);

        using var leitura = _banco.Novo();
        Assert.Equal(100m, (await leitura.ServiceCatalogItems.FirstAsync(s => s.Code == "ALINHAMENTO")).Price);
    }

    [Fact]
    public async Task Aplicar_reajusta_preco_fixo_e_valor_hora()
    {
        using var db = _banco.Novo();
        var resultado = await new PriceAdjustService(db)
            .ReajustarAsync(PriceAdjustTargets.Servicos, 10m, null, previa: false, apenasAtivos: true, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.False(resultado.Previa);
        // Inativo fora do lote.
        Assert.DoesNotContain(resultado.Itens, i => i.Codigo == "ANTIGO");

        using var leitura = _banco.Novo();
        Assert.Equal(110m, (await leitura.ServiceCatalogItems.FirstAsync(s => s.Code == "ALINHAMENTO")).Price);

        var correia = await leitura.ServiceCatalogItems.FirstAsync(s => s.Code == "CORREIA-DENT");
        Assert.Equal(132m, correia.HourlyRate);   // 120 + 10%
        Assert.Equal(528m, correia.Price);        // 4 h × 132
        Assert.Equal(50m, (await leitura.ServiceCatalogItems.FirstAsync(s => s.Code == "ANTIGO")).Price);
    }

    [Fact]
    public async Task Aplicar_em_pecas_mantem_o_markup_coerente()
    {
        using var db = _banco.Novo();
        await new PriceAdjustService(db)
            .ReajustarAsync(PriceAdjustTargets.Pecas, 20m, null, previa: false, apenasAtivos: true, CancellationToken.None);
        await db.SaveChangesAsync();

        using var leitura = _banco.Novo();
        var peca = await leitura.Parts.FirstAsync(p => p.Sku == "FO-1234");

        Assert.Equal(120m, peca.SalePrice);      // 100 + 20%
        Assert.Equal(50m, peca.CostPrice);       // custo não muda
        Assert.Equal(140m, peca.MarkupPercent);  // 50 → 120 = 140%
    }

    [Fact]
    public async Task Filtro_por_categoria_limita_o_lote()
    {
        using var db = _banco.Novo();
        var resultado = await new PriceAdjustService(db)
            .ReajustarAsync(PriceAdjustTargets.Servicos, 10m, "Motor", previa: true, apenasAtivos: true, CancellationToken.None);

        Assert.All(resultado.Itens, i => Assert.Equal("Motor", i.Categoria));
        Assert.DoesNotContain(resultado.Itens, i => i.Codigo == "ALINHAMENTO");
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(-95, false)]
    [InlineData(500, false)]
    [InlineData(8.5, true)]
    [InlineData(-10, true)]
    public void Percentual_fora_da_faixa_e_recusado(decimal percentual, bool valido) =>
        Assert.Equal(valido, PriceAdjustService.PercentualValido(percentual));

    public void Dispose() => _banco.Dispose();
}
