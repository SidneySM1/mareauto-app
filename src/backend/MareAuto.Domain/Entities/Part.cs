using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Peça do catálogo (DOMINIO §2.5; CAT-02). Os campos de saldo existem aqui, mas quem os MANTÉM é o
/// módulo <c>estoque</c> (<c>StockService</c>): o catálogo só declara, lê e exibe — nunca escreve
/// <see cref="StockQuantity"/>, <see cref="ReservedQuantity"/> nem <see cref="AverageCost"/>.
/// </summary>
public class Part : TenantEntity
{
    /// <summary>Código interno da oficina (único por oficina).</summary>
    public string Sku { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    /// <summary>Outros nomes da peça ("pastilha", "jogo de pastilhas") — entram na busca.</summary>
    public string[] Synonyms { get; set; } = [];

    public string? Description { get; set; }
    public string? Manufacturer { get; set; }

    /// <summary>Código do fabricante/original, muito usado para achar a peça.</summary>
    public string? ManufacturerCode { get; set; }

    public string? Barcode { get; set; }

    /// <summary>Unidade de venda: UN, L, KG, M, PAR, JG…</summary>
    public string Unit { get; set; } = "UN";

    /// <summary>Custo de compra. Só aparece para quem tem <c>catalogo.ver_custo_peca</c>.</summary>
    public decimal? CostPrice { get; set; }

    public decimal SalePrice { get; set; }

    /// <summary>% sobre o custo que gera o preço de venda (CAT-02); nulo quando o preço é digitado direto.</summary>
    public decimal? MarkupPercent { get; set; }

    /// <summary>Em que veículos serve ("Gol G5/G6 1.0") — entra na busca.</summary>
    public string? Application { get; set; }

    public int? WarrantyDays { get; set; }

    /// <summary>Saldo físico — mantido pelo <c>StockService</c> (módulo estoque).</summary>
    public decimal StockQuantity { get; set; }

    /// <summary>Reservado em OS aberta — mantido pelo <c>StockService</c>.</summary>
    public decimal ReservedQuantity { get; set; }

    /// <summary>Custo médio ponderado — recalculado pelo <c>StockService</c> a cada entrada.</summary>
    public decimal? AverageCost { get; set; }

    public decimal? MinStockQuantity { get; set; }

    /// <summary>Prateleira/gaveta.</summary>
    public string? Location { get; set; }

    /// <summary>Fornecedor preferido (<see cref="Supplier"/>, do próprio catálogo — CAT-06).</summary>
    public Guid? PreferredSupplierId { get; set; }
    public Supplier? PreferredSupplier { get; set; }

    public int UsageCount { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>Nome + SKU + sinônimos + fabricante + código do fabricante + aplicação, sem acento.</summary>
    public string SearchText { get; set; } = string.Empty;

    /// <summary>Saldo livre para reservar (nunca negativo na tela).</summary>
    public decimal SaldoDisponivel => StockQuantity - ReservedQuantity;
}
