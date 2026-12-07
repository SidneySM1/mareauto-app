using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Stock;

/// <summary>
/// Saldo, movimento e reserva de peça (EST-01, EST-02, EST-04, EST-05; API §17).
///
/// <b>Este serviço é o ÚNICO dono de <c>Part.StockQuantity</c>, <c>Part.ReservedQuantity</c> e
/// <c>Part.AverageCost</c></b> — a própria entidade <c>Part</c> (do módulo <c>catalogo</c>) diz isso
/// no resumo dela. Nenhum outro lugar escreve esses três campos; aqui eles só mudam junto com um
/// <see cref="StockMovement"/>, para o saldo e o histórico nunca discordarem.
///
/// <b>E ele NUNCA escreve <c>PartRequest.Status</c>.</b> O ciclo do pedido de peça é do módulo
/// <c>execucao</c>: separar e entregar passam pelo <c>IPartRequestService.AtualizarAsync</c>, que é
/// quem dispara a transição T25 da OS e publica <c>service_order.parts_received</c>. Mexer no status
/// na mão deixaria a OS parada em "aguardando peças" para sempre, sem erro nenhum aparecendo. Os ids
/// do nosso domínio (movimento, item de compra) são pendurados no pedido pelo
/// <c>VincularEstoqueAsync</c>, que não muda status nem publica evento.
/// </summary>
public interface IStockService
{
    // ───────────────────────── leitura ─────────────────────────

    /// <summary>
    /// Saldos por peça (<c>GET /api/estoque/saldos</c>). Abaixo do mínimo primeiro — é o que o
    /// estoquista precisa ver sem rolar a tela (TELAS §3.19).
    /// </summary>
    Task<PaginaDeSaldos> SaldosAsync(Guid tenantId, bool apenasAbaixoDoMinimo, string? busca, int skip, int take,
        CancellationToken ct);

    /// <summary>Extrato de movimentos (<c>GET /api/estoque/movimentos</c>), do mais recente ao mais antigo.</summary>
    Task<PaginaDeMovimentos> MovimentosAsync(Guid tenantId, Guid? pecaId, StockMovementType? tipo, DateOnly? de,
        DateOnly? ate, Guid? osId, int skip, int take, CancellationToken ct);

    /// <summary>
    /// Sugestão de compra (<c>GET /api/estoque/reposicao</c>): o que está abaixo do mínimo mais os
    /// pedidos de peça do pátio ainda em aberto, descontando o que já vem em pedido de compra —
    /// comprar de novo o que está a caminho é o erro mais caro desta tela.
    /// </summary>
    Task<IReadOnlyList<SugestaoDeReposicao>> ReposicaoAsync(Guid tenantId, CancellationToken ct);

    // ───────────────────────── escrita ─────────────────────────

    /// <summary>
    /// Movimento lançado na mão (<c>POST /api/estoque/movimentos</c>): <c>In</c>, <c>Out</c>,
    /// <c>Adjustment</c> ou <c>Return</c>. Reserva e liberação NÃO entram aqui: nascem de pedido de
    /// peça, nunca de digitação.
    /// </summary>
    Task<ResultadoDeMovimento> MovimentarAsync(NovoMovimento movimento, CancellationToken ct);

    /// <summary>
    /// Contagem de inventário (<c>POST /api/estoque/inventario</c>, EST-05): cada peça contada gera
    /// um <c>Adjustment</c> com o DELTA entre o contado e o saldo do sistema. Peça sem diferença não
    /// gera movimento — inventário que lança zero polui o extrato e esconde o que mudou de verdade.
    /// </summary>
    Task<ResultadoDeInventario> InventariarAsync(Inventario inventario, CancellationToken ct);

    /// <summary>
    /// Separar a peça do pedido do pátio: cria a <c>Reservation</c> e move o pedido para
    /// <c>Picked</c> pelo <c>IPartRequestService</c>. Sem o módulo <c>execucao</c> na árvore, devolve
    /// <c>operacao_invalida</c> em vez de estourar.
    /// </summary>
    Task<ResultadoDePedidoNoEstoque> SepararPedidoAsync(AcaoNoPedido acao, CancellationToken ct);

    /// <summary>
    /// Entregar a peça ao mecânico: libera a reserva (se houver), dá a baixa (<c>Out</c>) pelo custo
    /// médio vigente e move o pedido para <c>Delivered</c> — é essa última chamada que aplica T25 e
    /// publica <c>service_order.parts_received</c>.
    /// </summary>
    Task<ResultadoDePedidoNoEstoque> EntregarPedidoAsync(AcaoNoPedido acao, CancellationToken ct);

    /// <summary>
    /// Cancelar o pedido: libera a reserva e move o pedido para <c>Cancelled</c>. NÃO retoma a OS —
    /// "o fornecedor não tem a peça" não é "a peça chegou" (regra do próprio <c>execucao</c>).
    /// </summary>
    Task<ResultadoDePedidoNoEstoque> CancelarPedidoAsync(AcaoNoPedido acao, CancellationToken ct);

    // ───────── usado pelo PurchaseService, dentro da transação dele ─────────

    /// <summary>
    /// Aplica um movimento no saldo da peça e enfileira o <see cref="StockMovement"/> no contexto,
    /// <b>sem commit</b>: quem chama confirma. É o único caminho de escrita dos três campos de saldo
    /// de <c>Part</c>; o recebimento de compra passa por aqui item a item.
    /// </summary>
    Task<ResultadoDeAplicacao> AplicarAsync(Lancamento lancamento, CancellationToken ct);

    /// <summary>
    /// Entrega da peça por chegada de compra, <b>sem commit</b>: libera reserva, dá a baixa e chama o
    /// <c>IPartRequestService</c> para <c>Delivered</c> (T25). Usado pelo recebimento, que já está
    /// dentro da transação dele.
    /// </summary>
    Task<ResultadoDePedidoNoEstoque> EntregarPedidoSemCommitAsync(AcaoNoPedido acao, CancellationToken ct);

    /// <summary>
    /// Peças cujo saldo DISPONÍVEL está abaixo do mínimo — o recorte do <c>stock.below_minimum</c> e
    /// da lista de reposição, numa consulta só para as duas não discordarem.
    /// </summary>
    Task<IReadOnlyList<Part>> AbaixoDoMinimoAsync(Guid tenantId, CancellationToken ct);
}

// ───────────────────────── leitura ─────────────────────────

/// <summary>Linha da aba Saldos (API §17).</summary>
/// <param name="AComprar">Quanto falta para voltar ao mínimo (0 quando está acima).</param>
public sealed record SaldoDePeca(
    Guid PecaId,
    string Sku,
    string Nome,
    string Unidade,
    decimal Saldo,
    decimal Reservado,
    decimal Disponivel,
    decimal? Minimo,
    string? Localizacao,
    decimal? CustoMedio,
    decimal PrecoVenda,
    bool AbaixoDoMinimo,
    decimal AComprar,
    Guid? FornecedorPreferidoId,
    string? FornecedorPreferido,
    bool Ativa);

/// <summary>Números do topo da tela (TELAS §3.19), calculados sobre TODAS as peças, não sobre a página.</summary>
/// <param name="ValorEmEstoque">Soma de <c>saldo × custo médio</c> — o dinheiro parado na prateleira.</param>
public sealed record ResumoDeEstoque(int Pecas, int AbaixoDoMinimo, decimal ValorEmEstoque, decimal Reservado);

public sealed record PaginaDeSaldos(IReadOnlyList<SaldoDePeca> Itens, int Total, ResumoDeEstoque Resumo);

/// <summary>Movimento com os nomes já resolvidos, para o extrato não fazer uma consulta por linha.</summary>
public sealed record MovimentoComContexto(
    StockMovement Movimento,
    string PecaNome,
    string PecaSku,
    string PecaUnidade,
    int? OsNumero,
    int? CompraNumero,
    string? AtorNome);

public sealed record PaginaDeMovimentos(IReadOnlyList<MovimentoComContexto> Itens, int Total);

/// <summary>
/// Linha da sugestão de reposição (API §17).
/// </summary>
/// <param name="Sugerido">Quanto comprar: o que falta para o mínimo mais o que os pedidos do pátio pedem, menos o que já vem a caminho.</param>
/// <param name="PedidosAbertos">Pedidos de peça do pátio ainda em aberto para esta peça.</param>
/// <param name="EmCompra">Quantidade já pedida a fornecedor e ainda não recebida.</param>
/// <param name="TemPedidoBloqueante">Há carro parado esperando esta peça: compra na frente da fila.</param>
public sealed record SugestaoDeReposicao(
    Guid PecaId,
    string Sku,
    string Nome,
    string Unidade,
    decimal Saldo,
    decimal Reservado,
    decimal Disponivel,
    decimal? Minimo,
    decimal Sugerido,
    int PedidosAbertos,
    decimal EmCompra,
    bool TemPedidoBloqueante,
    decimal? CustoMedio,
    Guid? FornecedorPreferidoId,
    string? FornecedorPreferido);

// ───────────────────────── escrita ─────────────────────────

/// <summary>
/// Um lançamento no saldo de uma peça. Usado pelo movimento manual, pelo inventário, pela reserva e
/// pelo recebimento de compra — um caminho só para o saldo mudar.
/// </summary>
/// <param name="TenantId">Oficina.</param>
/// <param name="PecaId">Peça do catálogo.</param>
/// <param name="Tipo">Tipo do movimento (decide o sinal e qual saldo muda).</param>
/// <param name="Quantidade">Quantidade SEM sinal para <c>In</c>/<c>Out</c>/<c>Return</c>/reserva; COM sinal (delta) para <c>Adjustment</c>.</param>
/// <param name="CustoUnitario">Custo da entrada — é o número que entra no custo médio ponderado.</param>
/// <param name="Motivo">Por que o movimento existe, em português.</param>
/// <param name="AtorId">Quem lançou; nulo no worker.</param>
/// <param name="OsId">OS relacionada.</param>
/// <param name="QuoteItemId">Item do orçamento que consumiu a peça.</param>
/// <param name="PurchaseOrderId">Pedido de compra que originou a entrada.</param>
/// <param name="PartRequestId">Pedido de peça do pátio que gerou a reserva/baixa.</param>
public sealed record Lancamento(
    Guid TenantId,
    Guid PecaId,
    StockMovementType Tipo,
    decimal Quantidade,
    decimal? CustoUnitario = null,
    string? Motivo = null,
    Guid? AtorId = null,
    Guid? OsId = null,
    Guid? QuoteItemId = null,
    Guid? PurchaseOrderId = null,
    Guid? PartRequestId = null);

/// <summary><c>POST /api/estoque/movimentos</c> (API §17).</summary>
public sealed record NovoMovimento(
    Guid TenantId,
    Guid PecaId,
    StockMovementType Tipo,
    decimal Quantidade,
    string? Motivo,
    decimal? CustoUnitario = null,
    Guid? AtorId = null,
    string? AtorNome = null,
    Guid? OsId = null,
    uint? RowVersion = null);

/// <summary><c>POST /api/estoque/inventario</c> (API §17; EST-05).</summary>
public sealed record Inventario(
    Guid TenantId,
    IReadOnlyList<ContagemDePeca> Contagens,
    Guid? AtorId = null,
    string? AtorNome = null,
    string? Motivo = null);

/// <param name="Contado">Quanto foi encontrado na prateleira (nunca negativo).</param>
public sealed record ContagemDePeca(Guid PecaId, decimal Contado);

/// <summary>Ação do estoque sobre um pedido de peça do pátio (separar, entregar, cancelar).</summary>
/// <param name="Papel">Papel de quem agiu — as transições da OS são aplicadas em nome dele (DOMINIO §3).</param>
public sealed record AcaoNoPedido(
    Guid TenantId,
    Guid PedidoId,
    Guid AtorId,
    UserRole? Papel,
    string? AtorNome = null,
    string? Nota = null,
    DateOnly? Previsao = null);

/// <summary>Resultado de <c>AplicarAsync</c>: o movimento já no contexto (sem commit) ou o erro.</summary>
public sealed record ResultadoDeAplicacao(bool Ok, StockMovement? Movimento, Part? Peca = null, EstoqueErro? Erro = null)
{
    public static ResultadoDeAplicacao Falha(EstoqueErro erro) => new(false, null, null, erro);
}

/// <param name="AbaixoDoMinimo">O movimento deixou a peça abaixo do mínimo: a tela avisa na hora, sem esperar o job.</param>
public sealed record ResultadoDeMovimento(
    bool Ok,
    StockMovement? Movimento,
    Part? Peca = null,
    bool AbaixoDoMinimo = false,
    EstoqueErro? Erro = null)
{
    public static ResultadoDeMovimento Falha(EstoqueErro erro) => new(false, null, null, false, erro);
}

/// <param name="Ajustadas">Peças que tinham diferença e geraram ajuste.</param>
/// <param name="SemDiferenca">Peças contadas em que o sistema já estava certo.</param>
public sealed record ResultadoDeInventario(
    bool Ok,
    int Ajustadas,
    int SemDiferenca,
    IReadOnlyList<StockMovement> Movimentos,
    EstoqueErro? Erro = null)
{
    public static ResultadoDeInventario Falha(EstoqueErro erro) => new(false, 0, 0, [], erro);
}

/// <summary>
/// Resultado de uma ação sobre pedido de peça.
/// </summary>
/// <param name="Pedido">Pedido já com o status novo (quem o mudou foi o <c>execucao</c>).</param>
/// <param name="Movimento">Movimento de estoque gerado (reserva, baixa ou liberação).</param>
/// <param name="Transicao">Código da transição aplicada na OS (T25), quando houve.</param>
/// <param name="SemModuloExecucao">O módulo <c>execucao</c> não está na árvore: o estoque não inventa status.</param>
public sealed record ResultadoDePedidoNoEstoque(
    bool Ok,
    PartRequest? Pedido,
    StockMovement? Movimento = null,
    string? Transicao = null,
    bool SemModuloExecucao = false,
    EstoqueErro? Erro = null)
{
    public static ResultadoDePedidoNoEstoque Falha(EstoqueErro erro) => new(false, null, Erro: erro);
}
