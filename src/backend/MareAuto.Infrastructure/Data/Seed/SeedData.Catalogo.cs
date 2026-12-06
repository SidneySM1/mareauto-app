using MareAuto.Infrastructure.Services.Catalog;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data.Seed;

/// <summary>
/// Seed do módulo <c>catalogo</c> (PLANO §4.1). <see cref="SeedCatalogoAsync"/> entra em
/// <c>SeedData.PorTenant</c> (registrado no <c>AddCatalogo()</c>) e roda em TODO provisionamento:
/// ~40 serviços ligados aos tipos de manutenção, os 2 kits e 3 fornecedores de exemplo.
/// Idempotente — pode rodar a cada arranque com <c>Seed:Demo=true</c>.
/// </summary>
public static partial class SeedData
{
    public static async Task SeedCatalogoAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        await CatalogSeedDefaults.AplicarAsync(db, tenantId, incluirFornecedores: true, ct);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Demo: dá uso aos itens mais comuns para a busca do orçamento já nascer na ordem que a oficina
    /// espera (ordenação por <c>UsageCount</c>, CAT-04) em vez de ordem alfabética.
    /// </summary>
    public static async Task SeedCatalogoDemoAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var usos = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["OLEO-MOTOR"] = 48,
            ["FILTRO-OLEO"] = 44,
            ["REVISAO-GERAL"] = 31,
            ["PASTILHAS-DIANT"] = 27,
            ["ALINHAMENTO"] = 25,
            ["BALANCEAMENTO"] = 24,
            ["FILTRO-AR"] = 19,
            ["DIAGNOSTICO"] = 17,
            ["FLUIDO-FREIO"] = 12,
            ["AR-HIGIENIZA"] = 9,
        };

        var servicos = await db.ServiceCatalogItems.IgnoreQueryFilters()
            .Where(s => s.TenantId == tenantId)
            .ToListAsync(ct);

        var mexeu = false;
        foreach (var servico in servicos)
        {
            if (servico.UsageCount != 0 || !usos.TryGetValue(servico.Code, out var uso)) continue;
            servico.UsageCount = uso;
            mexeu = true;
        }

        if (mexeu) await db.SaveChangesAsync(ct);
    }
}
