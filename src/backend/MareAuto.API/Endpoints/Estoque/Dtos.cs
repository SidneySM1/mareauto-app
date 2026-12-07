using MareAuto.Domain.Enums;

namespace MareAuto.API.Endpoints.Estoque;

// ───────────────────────── Saldos (API §17) ─────────────────────────

/// <summary>
/// Linha de <c>GET /api/estoque/saldos</c>. Os campos do contrato de API §17 são
/// <c>{pecaId, sku, nome, saldo, reservado, disponivel, minimo, localizacao, custoMedio}</c>; o resto
/// é o que a tela precisa para não fazer uma segunda chamada por linha (preço, fornecedor preferido,
/// quanto falta comprar).
/// </summary>
public sealed record SaldoResponse(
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
    bool Ativa,
    // "20 L", "4 JG" — pronto para exibir.
    string SaldoRotulo);

/// <summary>Números do topo da tela (TELAS §3.19), sobre TODAS as peças e não sobre a página.</summary>
public sealed record ResumoDeEstoqueResponse(int Pecas, int AbaixoDoMinimo, decimal ValorEmEstoque, decimal Reservado);

/// <summary>Página de saldos com o resumo (a lista paginada padrão de API §0 mais o resumo).</summary>
public sealed record SaldosResponse(
    IReadOnlyList<SaldoResponse> Items,
    int Total,
    int Page,
    int PageSize,
    ResumoDeEstoqueResponse Resumo);

// ───────────────────────── Movimentos ─────────────────────────

/// <summary>Linha de <c>GET /api/estoque/movimentos</c>.</summary>
public sealed record MovimentoResponse(
    Guid Id,
    Guid PecaId,
    string PecaNome,
    string PecaSku,
    string Unidade,
    StockMovementType Tipo,
    string TipoRotulo,
    // Com sinal, como foi gravado (DOMINIO §2.16).
    decimal Quantidade,
    // Sem sinal, para exibir ao lado do rótulo do tipo.
    decimal QuantidadeAbsoluta,
    string QuantidadeRotulo,
    decimal? CustoUnitario,
    decimal? Valor,
    decimal SaldoDepois,
    decimal ReservadoDepois,
    Guid? OsId,
    int? OsNumero,
    Guid? CompraId,
    int? CompraNumero,
    Guid? PedidoPecaId,
    string? Motivo,
    Guid? AtorId,
    string? AtorNome,
    DateTime CriadoEm);

/// <summary><c>POST /api/estoque/movimentos</c>: <c>{pecaId, tipo, quantidade, custoUnitario?, motivo}</c>.</summary>
public sealed record NovoMovimentoBody(
    Guid? PecaId,
    string? Tipo,
    decimal? Quantidade,
    decimal? CustoUnitario,
    string? Motivo,
    Guid? OsId);

/// <param name="AbaixoDoMinimo">O movimento deixou a peça abaixo do mínimo: a tela avisa na hora, sem esperar o job.</param>
public sealed record MovimentoCriadoResponse(MovimentoResponse Movimento, SaldoResponse Saldo, bool AbaixoDoMinimo);

// ───────────────────────── Inventário (EST-05) ─────────────────────────

/// <summary><c>POST /api/estoque/inventario</c>: <c>{contagens:[{pecaId, contado}]}</c>.</summary>
public sealed record InventarioBody(IReadOnlyList<ContagemBody>? Contagens, string? Motivo);

public sealed record ContagemBody(Guid PecaId, decimal Contado);

public sealed record InventarioResponse(
    int Ajustadas,
    int SemDiferenca,
    IReadOnlyList<MovimentoResponse> Movimentos);

// ───────────────────────── Fila de pedidos de peça (EST-04) ─────────────────────────

/// <summary>
/// Linha da aba Pedidos de peça. Repete os campos de <c>PedidoDePecaDto</c> (API §9) que a tela do
/// estoquista usa, acrescentando o que só o estoque sabe: saldo e disponível da peça, se dá para
/// atender agora e se já existe reserva. Não reutiliza o DTO do <c>execucao</c> para o contrato
/// deste módulo não quebrar quando aquele crescer.
/// </summary>
public sealed record PedidoDeEstoqueResponse(
    Guid Id,
    Guid OsId,
    int? OsNumero,
    Guid? PecaId,
    string? PecaSku,
    string Descricao,
    decimal Quantidade,
    string QuantidadeRotulo,
    PartRequestUrgency Urgencia,
    string UrgenciaRotulo,
    bool Bloqueante,
    PartRequestStatus Status,
    string StatusRotulo,
    DateOnly? Previsao,
    string? Nota,
    string? Veiculo,
    string? Placa,
    string? Cliente,
    Guid? SolicitanteId,
    string? SolicitanteNome,
    DateTime CriadoEm,
    // Saldo físico da peça (null quando o pedido é texto livre).
    decimal? Saldo,
    decimal? Disponivel,
    // Já reservado para ESTE pedido.
    decimal Reservado,
    // Dá para separar agora: peça do catálogo com disponível suficiente.
    bool PodeSeparar,
    // Dá para entregar agora (separada, ou texto livre que não depende de saldo).
    bool PodeEntregar,
    // Precisa comprar: peça do catálogo sem disponível suficiente.
    bool PrecisaComprar);

/// <summary><c>POST /api/estoque/pedidos-peca/{id}/{separar|entregar|cancelar}</c>.</summary>
public sealed record AcaoNoPedidoBody(string? Nota, DateOnly? Previsao);

/// <param name="Transicao">Código da transição aplicada na OS (T25), quando houve.</param>
public sealed record PedidoDeEstoqueAcaoResponse(
    PedidoDeEstoqueResponse Pedido,
    MovimentoResponse? Movimento,
    string? Transicao);

// ───────────────────────── Compras (EST-03) ─────────────────────────

public sealed record ItemDeCompraResponse(
    Guid Id,
    Guid? PecaId,
    string? PecaSku,
    string Descricao,
    string Unidade,
    decimal Quantidade,
    decimal Recebida,
    decimal Pendente,
    decimal CustoUnitario,
    decimal Total,
    bool Recebido,
    Guid? PedidoPecaId);

public sealed record CompraResponse(
    Guid Id,
    int Numero,
    Guid FornecedorId,
    string Fornecedor,
    PurchaseOrderStatus Status,
    string StatusRotulo,
    DateOnly? Previsao,
    string PrevisaoRotulo,
    bool Atrasada,
    Guid? OsId,
    int? OsNumero,
    decimal Total,
    string? Observacoes,
    decimal RecebidoPercent,
    DateTime? EnviadaEm,
    DateTime? RecebidaEm,
    DateTime? CanceladaEm,
    string? MotivoCancelamento,
    bool PodeEditar,
    bool PodeEnviar,
    bool PodeReceber,
    bool PodeCancelar,
    DateTime CriadaEm,
    IReadOnlyList<ItemDeCompraResponse> Itens,
    // Telefone do fornecedor (E.164) para o `ContactActions` da linha: pedido atrasado rende
    // telefonema, e é a ação da tela. `null` quando o fornecedor não tem telefone cadastrado.
    string? FornecedorTelefone,
    bool FornecedorTemWhatsApp);

public sealed record ResumoDeComprasResponse(int Abertas, int Atrasadas, decimal TotalAberto);

public sealed record ComprasResponse(
    IReadOnlyList<CompraResponse> Items,
    int Total,
    int Page,
    int PageSize,
    ResumoDeComprasResponse Resumo);

/// <summary><c>POST/PUT /api/estoque/compras</c>: <c>{fornecedorId, previsao, osId?, itens:[…]}</c>.</summary>
public sealed record CompraBody(
    Guid? FornecedorId,
    DateOnly? Previsao,
    Guid? OsId,
    string? Observacoes,
    IReadOnlyList<ItemDeCompraBody>? Itens);

public sealed record ItemDeCompraBody(
    Guid? PecaId,
    string? Descricao,
    decimal? Quantidade,
    decimal? CustoUnitario,
    Guid? PartRequestId);

public sealed record MotivoBody(string? Motivo);

/// <summary><c>POST /api/estoque/compras/{id}/receber</c>: <c>{itens:[{itemId, quantidadeRecebida, custoUnitario?}]}</c>.</summary>
public sealed record RecebimentoBody(IReadOnlyList<ItemRecebidoBody>? Itens, string? Nota);

public sealed record ItemRecebidoBody(Guid ItemId, decimal? QuantidadeRecebida, decimal? CustoUnitario);

/// <param name="PedidosDestravados">Pedidos de peça do pátio que foram a <c>Delivered</c> (T25) com a chegada.</param>
public sealed record RecebimentoResponse(
    CompraResponse Compra,
    IReadOnlyList<MovimentoResponse> Movimentos,
    int PedidosDestravados,
    IReadOnlyList<string> Transicoes);

// ───────────────────────── Reposição ─────────────────────────

/// <summary>Linha de <c>GET /api/estoque/reposicao</c>.</summary>
public sealed record ReposicaoResponse(
    Guid PecaId,
    string Sku,
    string Nome,
    string Unidade,
    decimal Saldo,
    decimal Reservado,
    decimal Disponivel,
    decimal? Minimo,
    decimal Sugerido,
    string SugeridoRotulo,
    int PedidosAbertos,
    decimal EmCompra,
    bool TemPedidoBloqueante,
    decimal? CustoMedio,
    decimal? CustoEstimado,
    Guid? FornecedorPreferidoId,
    string? FornecedorPreferido);
