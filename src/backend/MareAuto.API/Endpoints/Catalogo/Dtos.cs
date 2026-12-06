using MareAuto.Domain.Enums;

namespace MareAuto.API.Endpoints.Catalogo;

// DTOs do módulo `catalogo` (API §6). Request em camelCase; dinheiro decimal; enums string.
// Campos de custo de peça (`custo`, `custoMedio`, `markupPercent`) só são preenchidos para quem tem
// `catalogo.ver_custo_peca`; campos de saldo só com o módulo Estoque ligado.

// ───────────────────────── Busca unificada ─────────────────────────

/// <summary>Uma linha de <c>GET /api/catalogo/busca</c>.</summary>
public sealed record BuscaItemResponse(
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
    bool Ativo);

// ───────────────────────── Serviços ─────────────────────────

public sealed record ServicoResponse(
    Guid Id,
    string Codigo,
    string Nome,
    string[] Sinonimos,
    string? Descricao,
    string Categoria,
    int MinutosPadrao,
    PriceType TipoPreco,
    string TipoPrecoRotulo,
    decimal Preco,
    decimal? ValorHora,
    decimal ValorHoraEfetivo,
    int? GarantiaDias,
    int? GarantiaKm,
    Guid? MaintenanceTypeId,
    decimal? ComissaoPercent,
    int UsoCount,
    bool Ativo,
    int Ordem);

public sealed record ServicoRequest(
    string? Codigo,
    string? Nome,
    string[]? Sinonimos,
    string? Descricao,
    string? Categoria,
    int? MinutosPadrao,
    PriceType? TipoPreco,
    decimal? Preco,
    decimal? ValorHora,
    int? GarantiaDias,
    int? GarantiaKm,
    Guid? MaintenanceTypeId,
    decimal? ComissaoPercent,
    bool? Ativo,
    int? Ordem);

// ───────────────────────── Peças ─────────────────────────

public sealed record PecaResponse(
    Guid Id,
    string Sku,
    string Nome,
    string[] Sinonimos,
    string? Descricao,
    string? Fabricante,
    string? CodigoFabricante,
    string? CodigoBarras,
    string Unidade,
    decimal? Custo,
    decimal PrecoVenda,
    decimal? MarkupPercent,
    string? Aplicacao,
    int? GarantiaDias,
    decimal? Saldo,
    decimal? Reservado,
    decimal? SaldoDisponivel,
    decimal? CustoMedio,
    decimal? EstoqueMinimo,
    string? Localizacao,
    Guid? FornecedorId,
    string? FornecedorNome,
    int UsoCount,
    bool Ativo,
    uint? RowVersion);

public sealed record PecaRequest(
    string? Sku,
    string? Nome,
    string[]? Sinonimos,
    string? Descricao,
    string? Fabricante,
    string? CodigoFabricante,
    string? CodigoBarras,
    string? Unidade,
    decimal? Custo,
    decimal? PrecoVenda,
    decimal? MarkupPercent,
    string? Aplicacao,
    int? GarantiaDias,
    decimal? EstoqueMinimo,
    string? Localizacao,
    Guid? FornecedorId,
    bool? Ativo,
    uint? RowVersion);

// ───────────────────────── Kits ─────────────────────────

public sealed record KitItemResponse(
    Guid? KitItemId,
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

public sealed record KitResponse(
    Guid Id,
    string Codigo,
    string Nome,
    string? Descricao,
    bool Ativo,
    int Ordem,
    IReadOnlyList<KitItemResponse> Itens,
    decimal Total,
    int MinutosTotais);

public sealed record KitItemRequest(Guid? ServicoId, Guid? PecaId, decimal? Quantidade);

public sealed record KitRequest(
    string? Codigo,
    string? Nome,
    string? Descricao,
    bool? Ativo,
    int? Ordem,
    KitItemRequest[]? Itens);

// ───────────────────────── Fornecedores ─────────────────────────

public sealed record FornecedorResponse(
    Guid Id,
    string Nome,
    string? Documento,
    string? DocumentoFormatado,
    string? Telefone,
    string? TelefoneFormatado,
    string? Email,
    string? Contato,
    int? PrazoEntregaDias,
    string? Observacoes,
    bool Ativo,
    int PecasVinculadas);

public sealed record FornecedorRequest(
    string? Nome,
    string? Documento,
    string? Telefone,
    string? Email,
    string? Contato,
    int? PrazoEntregaDias,
    string? Observacoes,
    bool? Ativo);

// ───────────────────────── Ações ─────────────────────────

public sealed record AtivoRequest(bool Ativo);

public sealed record ReajusteRequest(string? Alvo, decimal? Percentual, string? Categoria, bool? Previa, bool? ApenasAtivos);

public sealed record ReajusteItemResponse(string Tipo, Guid Id, string Codigo, string Nome, string? Categoria, decimal PrecoAntes, decimal PrecoDepois);

public sealed record ReajusteResponse(
    string Alvo,
    decimal Percentual,
    bool Previa,
    int Total,
    decimal SomaAntes,
    decimal SomaDepois,
    IReadOnlyList<ReajusteItemResponse> Itens);

public sealed record RestaurarPadraoResponse(int ServicosCriados, int KitsCriados, int FornecedoresCriados, int VinculosDeManutencao);

/// <summary>Opções que a tela usa nos selects (categorias e unidades), sem precisar embutir listas no front.</summary>
public sealed record CatalogoOpcoesResponse(
    IReadOnlyList<string> Categorias,
    IReadOnlyList<string> Unidades,
    IReadOnlyList<string> Fabricantes,
    decimal ValorHoraPadrao,
    bool EstoqueLigado,
    bool PodeVerCusto,
    bool PodeEditarServicos,
    bool PodeEditarPecas,
    bool PodeReajustar);
