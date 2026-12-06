using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Catalog;

/// <summary>Alvo do reajuste (valores do JSON, API §6).</summary>
public static class PriceAdjustTargets
{
    public const string Servicos = "servicos";
    public const string Pecas = "pecas";
}

/// <summary>Uma linha da prévia/aplicação: o que era e o que fica.</summary>
public sealed record PriceAdjustLine(
    string Tipo,
    Guid Id,
    string Codigo,
    string Nome,
    string? Categoria,
    decimal PrecoAntes,
    decimal PrecoDepois);

/// <summary>Resultado do reajuste: as linhas afetadas e se foi só prévia.</summary>
public sealed record PriceAdjustResult(
    string Alvo,
    decimal Percentual,
    bool Previa,
    IReadOnlyList<PriceAdjustLine> Itens)
{
    public int Total => Itens.Count;
    public decimal SomaAntes => Itens.Sum(i => i.PrecoAntes);
    public decimal SomaDepois => Itens.Sum(i => i.PrecoDepois);
}

/// <summary>
/// Reajuste em lote de preços (CAT-05). Só Dono/Gerente chegam aqui (<c>catalogo.reajustar</c>) e o
/// endpoint grava ActivityLog com <c>Highlight</c>. Sempre há prévia: a pessoa vê antes/depois item a
/// item antes de aplicar. Serviço por HORA não é reajustado pelo preço (ele é derivado do valor-hora):
/// o percentual entra no <c>HourlyRate</c> do item, e o preço é recalculado em seguida.
/// </summary>
public sealed class PriceAdjustService
{
    /// <summary>Limite de sanidade: -90% a +300% por operação, para dedo errado não zerar a tabela.</summary>
    public const decimal PercentualMinimo = -90m;
    public const decimal PercentualMaximo = 300m;

    private readonly AppDbContext _db;

    public PriceAdjustService(AppDbContext db) => _db = db;

    public static bool PercentualValido(decimal percentual) =>
        percentual != 0m && percentual >= PercentualMinimo && percentual <= PercentualMaximo;

    /// <summary>
    /// Calcula (e aplica, quando <paramref name="previa"/> é false) o reajuste. Nada é salvo aqui: o
    /// endpoint confirma com o <c>IUnitOfWork</c> na mesma transação do ActivityLog.
    /// </summary>
    public async Task<PriceAdjustResult> ReajustarAsync(string alvo, decimal percentual, string? categoria,
        bool previa, bool apenasAtivos, CancellationToken ct)
    {
        var linhas = new List<PriceAdjustLine>();
        var valorHoraPadrao = await _db.TenantSettings
            .Select(s => (decimal?)s.DefaultHourlyRate).FirstOrDefaultAsync(ct) ?? 120.00m;

        if (alvo == PriceAdjustTargets.Servicos)
        {
            var servicos = await _db.ServiceCatalogItems
                .Where(s => (!apenasAtivos || s.IsActive) && (categoria == null || s.Category == categoria))
                .OrderBy(s => s.Category).ThenBy(s => s.Name)
                .ToListAsync(ct);

            foreach (var s in servicos)
            {
                var antes = CatalogPricing.PrecoDoServico(s, valorHoraPadrao);
                decimal depois;
                if (s.PriceType == PriceType.Hourly)
                {
                    var horaNova = CatalogPricing.Reajustar(CatalogPricing.ValorHora(s, valorHoraPadrao), percentual);
                    if (!previa)
                    {
                        s.HourlyRate = horaNova;
                        CatalogPricing.AtualizarPreco(s, valorHoraPadrao);
                    }
                    depois = CatalogPricing.Centavos(horaNova * s.StandardMinutes / 60m);
                }
                else
                {
                    depois = CatalogPricing.Reajustar(antes, percentual);
                    if (!previa) s.Price = depois;
                }

                if (antes != depois)
                    linhas.Add(new PriceAdjustLine(CatalogKinds.Servico, s.Id, s.Code, s.Name, s.Category, antes, depois));
            }
        }
        else
        {
            var pecas = await _db.Parts
                .Where(p => (!apenasAtivos || p.IsActive) && (categoria == null || p.Manufacturer == categoria))
                .OrderBy(p => p.Name)
                .ToListAsync(ct);

            foreach (var p in pecas)
            {
                var antes = CatalogPricing.Centavos(p.SalePrice);
                var depois = CatalogPricing.Reajustar(antes, percentual);
                if (antes == depois) continue;

                if (!previa)
                {
                    p.SalePrice = depois;
                    // Reajustar o preço muda o markup efetivo; mantém os dois coerentes.
                    p.MarkupPercent = CatalogPricing.MarkupDe(p.CostPrice, depois);
                }
                linhas.Add(new PriceAdjustLine(CatalogKinds.Peca, p.Id, p.Sku, p.Name, p.Manufacturer, antes, depois));
            }
        }

        return new PriceAdjustResult(alvo, percentual, previa, linhas);
    }
}
