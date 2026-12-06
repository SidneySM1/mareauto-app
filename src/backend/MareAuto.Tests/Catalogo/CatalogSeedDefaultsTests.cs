using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Catalog;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Catalogo;

/// <summary>
/// Catálogo padrão (PLANO §4.1) e "Restaurar catálogo padrão" (CAT-01): a oficina nova nasce com
/// ~40 serviços, 2 kits e 3 fornecedores, e rodar de novo NÃO duplica nada.
/// </summary>
public sealed class CatalogSeedDefaultsTests : IDisposable
{
    private readonly CatalogoBanco _banco = new();

    [Fact]
    public async Task Provisionamento_cria_servicos_kits_e_fornecedores()
    {
        using var db = _banco.NovoSemTenant();
        var r = await CatalogSeedDefaults.AplicarAsync(db, _banco.TenantId, incluirFornecedores: true, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.True(r.ServicosCriados >= 40, $"esperado ~40 serviços, criados {r.ServicosCriados}");
        Assert.Equal(2, r.KitsCriados);
        Assert.Equal(3, r.FornecedoresCriados);

        using var leitura = _banco.Novo();
        Assert.Equal(r.ServicosCriados, await leitura.ServiceCatalogItems.CountAsync());
        Assert.Equal(2, await leitura.Kits.CountAsync());
        Assert.Equal(3, await leitura.Suppliers.CountAsync());
        Assert.True(await leitura.ServiceCatalogItems.AllAsync(s => s.IsActive));
    }

    [Fact]
    public async Task Rodar_de_novo_nao_duplica_nada()
    {
        using var db = _banco.NovoSemTenant();
        await CatalogSeedDefaults.AplicarAsync(db, _banco.TenantId, incluirFornecedores: true, CancellationToken.None);
        await db.SaveChangesAsync();

        var r = await CatalogSeedDefaults.AplicarAsync(db, _banco.TenantId, incluirFornecedores: true, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.Equal(0, r.ServicosCriados);
        Assert.Equal(0, r.KitsCriados);
        Assert.Equal(0, r.FornecedoresCriados);

        using var leitura = _banco.Novo();
        Assert.Equal(CatalogSeedDefaults.Servicos.Count, await leitura.ServiceCatalogItems.CountAsync());
        Assert.Equal(2, await leitura.Kits.CountAsync());
    }

    [Fact]
    public async Task Servico_por_hora_nasce_com_preco_do_valor_hora_da_oficina()
    {
        using var db = _banco.NovoSemTenant();
        await CatalogSeedDefaults.AplicarAsync(db, _banco.TenantId, incluirFornecedores: false, CancellationToken.None);
        await db.SaveChangesAsync();

        using var leitura = _banco.Novo();
        var correia = await leitura.ServiceCatalogItems.FirstAsync(s => s.Code == "CORREIA-DENT");

        Assert.Equal(PriceType.Hourly, correia.PriceType);
        Assert.Null(correia.HourlyRate); // usa o valor-hora da oficina
        Assert.Equal(240, correia.StandardMinutes);
        Assert.Equal(480m, correia.Price); // 4 h × R$ 120,00
    }

    [Fact]
    public async Task Kits_padrao_nascem_com_os_servicos_dentro()
    {
        using var db = _banco.NovoSemTenant();
        await CatalogSeedDefaults.AplicarAsync(db, _banco.TenantId, incluirFornecedores: false, CancellationToken.None);
        await db.SaveChangesAsync();

        using var leitura = _banco.Novo();
        var kitOleo = await leitura.Kits.Include(k => k.Items).FirstAsync(k => k.Code == "KIT-OLEO");
        var kitRevisao = await leitura.Kits.Include(k => k.Items).FirstAsync(k => k.Code == "KIT-REV10");

        Assert.Equal("Troca de óleo completa", kitOleo.Name);
        Assert.Equal(2, kitOleo.Items.Count);
        Assert.Equal("Revisão 10 mil", kitRevisao.Name);
        Assert.Equal(8, kitRevisao.Items.Count);
        // Todas as linhas apontam para exatamente um serviço ou peça.
        Assert.All(kitRevisao.Items, i => Assert.True(i.ReferenciaValida));
    }

    [Fact]
    public async Task Sem_a_tabela_de_tipos_de_manutencao_o_catalogo_nasce_sem_vinculo()
    {
        // SQLite dos testes não tem a tabela do módulo `manutencao`: o seed segue em frente.
        using var db = _banco.NovoSemTenant();
        var r = await CatalogSeedDefaults.AplicarAsync(db, _banco.TenantId, incluirFornecedores: false, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.Equal(0, r.VinculosDeManutencao);

        using var leitura = _banco.Novo();
        Assert.True(await leitura.ServiceCatalogItems.AllAsync(s => s.MaintenanceTypeId == null));
    }

    [Fact]
    public async Task Restaurar_padrao_recria_so_o_que_falta_e_religa_a_manutencao_por_codigo()
    {
        // Simula o módulo `manutencao` registrando o resolvedor código → id (PLANO §3.5).
        var oilChange = Guid.CreateVersion7();
        var brakePads = Guid.CreateVersion7();
        CatalogSeedDefaults.ResolvedorDeTiposDeManutencao = (_, _, _) =>
            Task.FromResult<IReadOnlyDictionary<string, Guid>>(new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase)
            {
                ["OilChange"] = oilChange,
                ["BrakePads"] = brakePads,
            });

        try
        {
            using var db = _banco.NovoSemTenant();
            await CatalogSeedDefaults.AplicarAsync(db, _banco.TenantId, incluirFornecedores: false, CancellationToken.None);
            await db.SaveChangesAsync();

            // A oficina apaga um serviço padrão que não está em kit nenhum (os de kit têm FK
            // Restrict de propósito: lá se desativa, não se apaga); "Restaurar padrão" devolve só ele.
            using (var edicao = _banco.Novo())
            {
                var lampada = await edicao.ServiceCatalogItems.FirstAsync(s => s.Code == "LAMPADA");
                edicao.ServiceCatalogItems.Remove(lampada);
                await edicao.SaveChangesAsync();
            }

            using var restauro = _banco.Novo();
            var r = await CatalogSeedDefaults.AplicarAsync(restauro, _banco.TenantId, incluirFornecedores: false, CancellationToken.None);
            await restauro.SaveChangesAsync();

            Assert.Equal(1, r.ServicosCriados);
            Assert.Equal(0, r.KitsCriados);

            using var leitura = _banco.Novo();
            Assert.Equal(oilChange, (await leitura.ServiceCatalogItems.FirstAsync(s => s.Code == "OLEO-MOTOR")).MaintenanceTypeId);
            Assert.Equal(brakePads, (await leitura.ServiceCatalogItems.FirstAsync(s => s.Code == "PASTILHAS-DIANT")).MaintenanceTypeId);
            Assert.Equal(CatalogSeedDefaults.Servicos.Count, await leitura.ServiceCatalogItems.CountAsync());
        }
        finally
        {
            CatalogSeedDefaults.ResolvedorDeTiposDeManutencao = null;
        }
    }

    public void Dispose() => _banco.Dispose();
}
