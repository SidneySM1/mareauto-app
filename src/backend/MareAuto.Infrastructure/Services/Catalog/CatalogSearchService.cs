using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Catalog;

/// <summary>Tipos que a busca unificada devolve (valores do JSON, API §6).</summary>
public static class CatalogKinds
{
    public const string Servico = "servico";
    public const string Peca = "peca";
    public const string Kit = "kit";

    public static readonly string[] Todos = [Servico, Peca, Kit];
}

/// <summary>
/// Uma linha da busca unificada (API §6). <see cref="Custo"/> e <see cref="Saldo"/> vêm preenchidos do
/// banco; é o ENDPOINT que os esconde conforme <c>catalogo.ver_custo_peca</c> e a flag de estoque.
/// </summary>
public sealed record CatalogSearchHit(
    string Tipo,
    Guid Id,
    string Codigo,
    string Nome,
    decimal Preco,
    int? Minutos,
    decimal? Saldo,
    decimal? Custo,
    string? Unidade,
    int? GarantiaDias,
    int? GarantiaKm,
    Guid? MaintenanceTypeId,
    int UsageCount,
    bool Ativo);

/// <summary>Linha de kit já resolvida em serviço/peça, pronta para virar <c>QuoteItem</c>.</summary>
public sealed record KitItemExpandido(
    Guid KitItemId,
    string Tipo,
    Guid? ServicoId,
    Guid? PecaId,
    string Codigo,
    string Nome,
    decimal Quantidade,
    decimal PrecoUnitario,
    decimal Total,
    int? Minutos,
    string? Unidade,
    int? GarantiaDias,
    int? GarantiaKm,
    Guid? MaintenanceTypeId,
    bool Ativo);

/// <summary>Kit com as linhas expandidas e os totais (o orçamento insere uma linha por item).</summary>
public sealed record KitExpandido(
    Guid Id,
    string Codigo,
    string Nome,
    string? Descricao,
    bool Ativo,
    IReadOnlyList<KitItemExpandido> Itens,
    decimal Total,
    int MinutosTotais);

/// <summary>
/// Busca unificada do catálogo e expansão de kit (CAT-03, CAT-04). É o que faz o orçamento inserir
/// itens rápido: um campo, uma chamada, serviços + peças + kits ordenados pelo que a oficina mais usa.
/// </summary>
public interface ICatalogSearchService
{
    Task<IReadOnlyList<CatalogSearchHit>> BuscarAsync(string? q, IReadOnlyCollection<string>? tipos, int limite,
        bool apenasAtivos = true, CancellationToken ct = default);

    Task<KitExpandido?> ExpandirKitAsync(Guid kitId, CancellationToken ct = default);

    /// <summary>Soma 1 ao <c>UsageCount</c> dos itens escolhidos (chamado quando o orçamento os insere).</summary>
    Task ContarUsoAsync(IEnumerable<Guid> servicoIds, IEnumerable<Guid> pecaIds, CancellationToken ct = default);
}

public sealed class CatalogSearchService : ICatalogSearchService
{
    public const int LimitePadrao = 20;
    public const int LimiteMaximo = 50;

    private readonly AppDbContext _db;

    public CatalogSearchService(AppDbContext db) => _db = db;

    public async Task<IReadOnlyList<CatalogSearchHit>> BuscarAsync(string? q, IReadOnlyCollection<string>? tipos, int limite,
        bool apenasAtivos = true, CancellationToken ct = default)
    {
        limite = Math.Clamp(limite <= 0 ? LimitePadrao : limite, 1, LimiteMaximo);
        var quais = tipos is { Count: > 0 } ? tipos : CatalogKinds.Todos;
        var termo = CatalogText.TermoLike(q);
        var padrao = $"%{termo}%";
        var buscando = termo.Length > 0;

        var valorHora = await ValorHoraPadraoAsync(ct);
        var resultado = new List<CatalogSearchHit>(limite * quais.Count);

        if (quais.Contains(CatalogKinds.Servico))
        {
            var servicos = await _db.ServiceCatalogItems
                .Where(s => (!apenasAtivos || s.IsActive) && (!buscando || EF.Functions.Like(s.SearchText, padrao)))
                .OrderByDescending(s => s.UsageCount).ThenBy(s => s.SortOrder).ThenBy(s => s.Name)
                .Take(limite)
                .ToListAsync(ct);

            resultado.AddRange(servicos.Select(s => new CatalogSearchHit(
                CatalogKinds.Servico, s.Id, s.Code, s.Name,
                CatalogPricing.PrecoDoServico(s, valorHora),
                s.StandardMinutes, null, null, null,
                s.WarrantyDays, s.WarrantyKm, s.MaintenanceTypeId, s.UsageCount, s.IsActive)));
        }

        if (quais.Contains(CatalogKinds.Peca))
        {
            var pecas = await _db.Parts
                .Where(p => (!apenasAtivos || p.IsActive) && (!buscando || EF.Functions.Like(p.SearchText, padrao)))
                .OrderByDescending(p => p.UsageCount).ThenBy(p => p.Name)
                .Take(limite)
                .ToListAsync(ct);

            resultado.AddRange(pecas.Select(p => new CatalogSearchHit(
                CatalogKinds.Peca, p.Id, p.Sku, p.Name,
                CatalogPricing.Centavos(p.SalePrice),
                null, p.SaldoDisponivel, p.CostPrice, p.Unit,
                p.WarrantyDays, null, null, p.UsageCount, p.IsActive)));
        }

        if (quais.Contains(CatalogKinds.Kit))
        {
            var kits = await _db.Kits
                .Include(k => k.Items)
                .Where(k => (!apenasAtivos || k.IsActive) && (!buscando || EF.Functions.Like(k.SearchText, padrao)))
                .OrderBy(k => k.SortOrder).ThenBy(k => k.Name)
                .Take(limite)
                .ToListAsync(ct);

            // O preço do kit é a soma dos itens: a tela mostra "a partir de" sem o orçamento existir.
            foreach (var kit in kits)
            {
                var expandido = await ExpandirAsync(kit.Id, valorHora, ct);
                resultado.Add(new CatalogSearchHit(
                    CatalogKinds.Kit, kit.Id, kit.Code, kit.Name,
                    expandido?.Total ?? 0m,
                    expandido?.MinutosTotais, null, null, null,
                    null, null, null, 0, kit.IsActive));
            }
        }

        return resultado
            .OrderByDescending(h => h.UsageCount)
            .ThenBy(h => h.Nome, StringComparer.CurrentCultureIgnoreCase)
            .Take(limite)
            .ToList();
    }

    public async Task<KitExpandido?> ExpandirKitAsync(Guid kitId, CancellationToken ct = default) =>
        await ExpandirAsync(kitId, await ValorHoraPadraoAsync(ct), ct);

    private async Task<KitExpandido?> ExpandirAsync(Guid kitId, decimal valorHora, CancellationToken ct)
    {
        var kit = await _db.Kits
            .Include(k => k.Items).ThenInclude(i => i.ServiceCatalogItem)
            .Include(k => k.Items).ThenInclude(i => i.Part)
            .FirstOrDefaultAsync(k => k.Id == kitId, ct);
        if (kit is null) return null;

        var itens = new List<KitItemExpandido>(kit.Items.Count);
        foreach (var item in kit.Items.OrderBy(i => i.SortOrder).ThenBy(i => i.CreatedAt))
        {
            if (item.ServiceCatalogItem is { } servico)
            {
                var unitario = CatalogPricing.PrecoDoServico(servico, valorHora);
                itens.Add(new KitItemExpandido(
                    item.Id, CatalogKinds.Servico, servico.Id, null, servico.Code, servico.Name,
                    item.Quantity, unitario, CatalogPricing.Centavos(unitario * item.Quantity),
                    (int)Math.Round(servico.StandardMinutes * item.Quantity, MidpointRounding.AwayFromZero),
                    null, servico.WarrantyDays, servico.WarrantyKm, servico.MaintenanceTypeId, servico.IsActive));
            }
            else if (item.Part is { } peca)
            {
                var unitario = CatalogPricing.Centavos(peca.SalePrice);
                itens.Add(new KitItemExpandido(
                    item.Id, CatalogKinds.Peca, null, peca.Id, peca.Sku, peca.Name,
                    item.Quantity, unitario, CatalogPricing.Centavos(unitario * item.Quantity),
                    null, peca.Unit, peca.WarrantyDays, null, null, peca.IsActive));
            }
        }

        return new KitExpandido(
            kit.Id, kit.Code, kit.Name, kit.Description, kit.IsActive, itens,
            CatalogPricing.Centavos(itens.Sum(i => i.Total)),
            itens.Sum(i => i.Minutos ?? 0));
    }

    public async Task ContarUsoAsync(IEnumerable<Guid> servicoIds, IEnumerable<Guid> pecaIds, CancellationToken ct = default)
    {
        var servicos = servicoIds.Distinct().ToArray();
        var pecas = pecaIds.Distinct().ToArray();

        if (servicos.Length > 0)
            foreach (var s in await _db.ServiceCatalogItems.Where(s => servicos.Contains(s.Id)).ToListAsync(ct))
                s.UsageCount++;

        if (pecas.Length > 0)
            foreach (var p in await _db.Parts.Where(p => pecas.Contains(p.Id)).ToListAsync(ct))
                p.UsageCount++;
    }

    /// <summary>Valor-hora da oficina; sem <c>TenantSettings</c> (worker sem tenant) cai no padrão de DOMINIO §2.2.</summary>
    private async Task<decimal> ValorHoraPadraoAsync(CancellationToken ct)
    {
        var valor = await _db.TenantSettings.Select(s => (decimal?)s.DefaultHourlyRate).FirstOrDefaultAsync(ct);
        return valor ?? 120.00m;
    }
}
