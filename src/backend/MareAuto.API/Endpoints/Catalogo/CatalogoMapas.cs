using MareAuto.API.Common;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Catalog;

namespace MareAuto.API.Endpoints.Catalogo;

/// <summary>
/// Entidade → DTO do catálogo, com os recortes de permissão aplicados num lugar só: custo de peça
/// (<c>catalogo.ver_custo_peca</c>) e campos de saldo (módulo Estoque). Mapear em dois lugares é como
/// o custo acaba vazando para o mecânico.
/// </summary>
internal static class CatalogoMapas
{
    internal static ServicoResponse Servico(ServiceCatalogItem s, decimal valorHoraPadrao) => new(
        s.Id,
        s.Code,
        s.Name,
        s.Synonyms,
        s.Description,
        s.Category,
        s.StandardMinutes,
        s.PriceType,
        Rotulos.TipoDePreco(s.PriceType),
        CatalogPricing.PrecoDoServico(s, valorHoraPadrao),
        s.HourlyRate,
        CatalogPricing.ValorHora(s, valorHoraPadrao),
        s.WarrantyDays,
        s.WarrantyKm,
        s.MaintenanceTypeId,
        s.CommissionPercent,
        s.UsageCount,
        s.IsActive,
        s.SortOrder);

    internal static PecaResponse Peca(AppDbContext db, Part p, bool verCusto, bool estoqueLigado, string? fornecedorNome) => new(
        p.Id,
        p.Sku,
        p.Name,
        p.Synonyms,
        p.Description,
        p.Manufacturer,
        p.ManufacturerCode,
        p.Barcode,
        p.Unit,
        verCusto ? p.CostPrice : null,
        p.SalePrice,
        verCusto ? p.MarkupPercent : null,
        p.Application,
        p.WarrantyDays,
        estoqueLigado ? p.StockQuantity : null,
        estoqueLigado ? p.ReservedQuantity : null,
        estoqueLigado ? p.SaldoDisponivel : null,
        verCusto && estoqueLigado ? p.AverageCost : null,
        estoqueLigado ? p.MinStockQuantity : null,
        estoqueLigado ? p.Location : null,
        p.PreferredSupplierId,
        fornecedorNome,
        p.UsageCount,
        p.IsActive,
        CatalogoAcesso.RowVersion(db, p));

    internal static KitItemResponse KitItem(KitItemExpandido i) => new(
        i.KitItemId,
        i.Tipo,
        i.ServicoId,
        i.PecaId,
        i.Codigo,
        i.Nome,
        i.Quantidade,
        i.PrecoUnitario,
        i.Total,
        i.Minutos,
        i.Unidade,
        i.GarantiaDias,
        i.GarantiaKm,
        i.MaintenanceTypeId,
        i.Ativo);

    internal static KitResponse Kit(KitExpandido k, int ordem) => new(
        k.Id,
        k.Codigo,
        k.Nome,
        k.Descricao,
        k.Ativo,
        ordem,
        k.Itens.Select(KitItem).ToList(),
        k.Total,
        k.MinutosTotais);

    internal static FornecedorResponse Fornecedor(Supplier f, int pecasVinculadas) => new(
        f.Id,
        f.Name,
        f.Document,
        FormatarDocumento(f.Document),
        f.Phone,
        string.IsNullOrEmpty(f.Phone) ? null : Telefone.Formatar(f.Phone),
        f.Email,
        f.ContactName,
        f.LeadTimeDays,
        f.Notes,
        f.IsActive,
        pecasVinculadas);

    internal static BuscaItemResponse Busca(CatalogSearchHit h, bool verCusto, bool estoqueLigado) => new(
        h.Tipo,
        h.Id,
        h.Codigo,
        h.Nome,
        h.Preco,
        h.Minutos,
        estoqueLigado ? h.Saldo : null,
        verCusto ? h.Custo : null,
        h.Unidade,
        h.GarantiaDias,
        h.GarantiaKm,
        h.MaintenanceTypeId,
        h.Ativo);

    private static string? FormatarDocumento(string? documento) => Documentos.TipoDe(documento) switch
    {
        Documentos.Tipo.Cpf => Documentos.FormatarCpf(documento),
        Documentos.Tipo.Cnpj => Documentos.FormatarCnpj(documento),
        _ => documento,
    };
}
