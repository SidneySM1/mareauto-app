using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Stock;

/// <summary>
/// Pedido de compra (EST-03; API §17). O fornecedor é do CATÁLOGO (CAT-06): aqui só se referencia e
/// se valida a existência pelo <c>SupplierService</c>.
///
/// O recebimento é a operação que mais faz coisas de uma vez, e por isso vive atrás de uma porta só:
/// gera a ENTRADA (que recalcula o custo médio ponderado), muda o status do pedido, e para cada
/// linha ligada a um pedido de peça do pátio chama o <c>IStockService</c> para dar a baixa e mover o
/// <c>PartRequest</c> a <c>Delivered</c> — o que aplica T25 e tira a OS de "aguardando peças".
/// Tudo numa transação: receber metade e deixar a OS parada seria pior que não receber.
/// </summary>
public interface IPurchaseService
{
    Task<PurchaseOrder?> ObterAsync(Guid tenantId, Guid id, CancellationToken ct);

    Task<PaginaDeCompras> ListarAsync(Guid tenantId, PurchaseOrderStatus? status, Guid? fornecedorId, Guid? osId,
        string? busca, int skip, int take, CancellationToken ct);

    Task<ResultadoDeCompra> CriarAsync(NovaCompra compra, CancellationToken ct);

    /// <summary>Edita cabeçalho e itens. Só no rascunho: pedido já enviado ao fornecedor não muda sozinho.</summary>
    Task<ResultadoDeCompra> AtualizarAsync(Guid id, NovaCompra compra, CancellationToken ct);

    /// <summary>Marca como enviado ao fornecedor e repassa a previsão aos pedidos de peça ligados.</summary>
    Task<ResultadoDeCompra> EnviarAsync(AcaoNaCompra acao, CancellationToken ct);

    /// <summary>Cancela o pedido. Só antes de qualquer recebimento (entrada registrada não se desfaz por cancelamento).</summary>
    Task<ResultadoDeCompra> CancelarAsync(AcaoNaCompra acao, CancellationToken ct);

    /// <summary>
    /// Conferência de chegada item a item (API §17): <c>In</c> no estoque com o custo real,
    /// <c>PartiallyReceived</c>/<c>Received</c> no pedido e destrava do <c>PartRequest</c> (T25).
    /// </summary>
    Task<ResultadoDeRecebimento> ReceberAsync(Recebimento recebimento, CancellationToken ct);
}

/// <summary>
/// Compra com os nomes resolvidos, para a lista não consultar fornecedor por linha.
/// </summary>
/// <param name="Telefone">Telefone do fornecedor em E.164. Pedido atrasado rende telefonema, e é a
/// ação da linha — por isso o telefone vem com a lista, e não numa segunda chamada.</param>
/// <param name="TemWhatsApp">O telefone é celular: o botão de WhatsApp aparece ao lado do de ligar.</param>
public sealed record CompraComContexto(
    PurchaseOrder Compra,
    string Fornecedor,
    int? OsNumero,
    decimal RecebidoPercent,
    string? Telefone = null,
    bool TemWhatsApp = false);

public sealed record PaginaDeCompras(IReadOnlyList<CompraComContexto> Itens, int Total, ResumoDeCompras Resumo);

/// <param name="Abertas">Rascunho + enviadas + recebidas em parte.</param>
/// <param name="Atrasadas">Previsão no passado e ainda não recebidas: é a lista que rende telefonema.</param>
public sealed record ResumoDeCompras(int Abertas, int Atrasadas, decimal TotalAberto);

/// <summary><c>POST/PUT /api/estoque/compras</c> (API §17).</summary>
public sealed record NovaCompra(
    Guid TenantId,
    Guid FornecedorId,
    IReadOnlyList<ItemDeCompra> Itens,
    DateOnly? Previsao = null,
    Guid? OsId = null,
    string? Observacoes = null,
    Guid? AtorId = null,
    string? AtorNome = null);

/// <param name="PecaId">Peça do catálogo; sem ela a linha não gera movimento de estoque no recebimento.</param>
/// <param name="PartRequestId">Pedido de peça do pátio que esta linha atende (destrava T25 ao receber).</param>
public sealed record ItemDeCompra(
    Guid? PecaId,
    string? Descricao,
    decimal Quantidade,
    decimal CustoUnitario,
    Guid? PartRequestId = null);

public sealed record AcaoNaCompra(
    Guid TenantId,
    Guid CompraId,
    Guid? AtorId,
    UserRole? Papel,
    string? AtorNome = null,
    string? Motivo = null);

/// <summary><c>POST /api/estoque/compras/{id}/receber</c> (API §17).</summary>
public sealed record Recebimento(
    Guid TenantId,
    Guid CompraId,
    IReadOnlyList<ItemRecebido> Itens,
    Guid? AtorId,
    UserRole? Papel,
    string? AtorNome = null,
    string? Nota = null);

/// <param name="CustoUnitario">Custo real da nota, quando veio diferente do pedido — é ESTE que entra no custo médio.</param>
public sealed record ItemRecebido(Guid ItemId, decimal QuantidadeRecebida, decimal? CustoUnitario = null);

public sealed record ResultadoDeCompra(bool Ok, PurchaseOrder? Compra, EstoqueErro? Erro = null)
{
    public static ResultadoDeCompra Falha(EstoqueErro erro) => new(false, null, erro);
}

/// <param name="Movimentos">Entradas geradas no estoque.</param>
/// <param name="PedidosDestravados">Pedidos de peça do pátio que foram a <c>Delivered</c> (T25).</param>
/// <param name="Transicoes">Códigos das transições aplicadas nas OS (T25), para a tela dizer o que mudou.</param>
public sealed record ResultadoDeRecebimento(
    bool Ok,
    PurchaseOrder? Compra,
    IReadOnlyList<StockMovement> Movimentos,
    int PedidosDestravados,
    IReadOnlyList<string> Transicoes,
    EstoqueErro? Erro = null)
{
    public static ResultadoDeRecebimento Falha(EstoqueErro erro) => new(false, null, [], 0, [], erro);
}
