using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Execution;

/// <summary>
/// <b>A PORTA DO MÓDULO <c>execucao</c> PARA O MÓDULO <c>estoque</c></b> (PLANO §3.16) e a regra de
/// pedido de peça do pátio (EXE-04; RN-23).
///
/// O pedido de peça existe COM OU SEM Estoque ligado: é a conversa "preciso desta peça" entre o
/// mecânico e o balcão. O que o Estoque acrescenta é o efeito material — reserva, baixa e item de
/// compra —, e para isso ele:
/// <list type="bullet">
///   <item>lê a fila com <see cref="FilaAsync"/> (ou <see cref="DaOsAsync"/>);</item>
///   <item>muda o ciclo com <see cref="AtualizarAsync"/> (<c>Picked</c> ao separar, <c>Delivered</c> ao
///   entregar) — é esta chamada que dispara T25 e <c>service_order.parts_received</c>, então o Estoque
///   NÃO deve escrever <c>PartRequest.Status</c> direto;</item>
///   <item>pendura os ids do seu domínio com <see cref="VincularEstoqueAsync"/>
///   (<c>StockMovementId</c>, <c>PurchaseOrderItemId</c>, previsão e recado do fornecedor), sem tocar
///   na entidade de outro módulo.</item>
/// </list>
/// </summary>
public interface IPartRequestService
{
    Task<PartRequest?> ObterAsync(Guid tenantId, Guid id, CancellationToken ct);

    /// <summary>Pedidos de uma OS, do mais recente para o mais antigo.</summary>
    Task<IReadOnlyList<PartRequest>> DaOsAsync(Guid tenantId, Guid osId, CancellationToken ct);

    /// <summary>
    /// Fila do estoquista/recepção (<c>GET /api/execucao/pedidos-peca?status=</c>). Sem
    /// <paramref name="status"/> devolve os EM ABERTO (<c>Requested</c> + <c>Picked</c>), que é o que
    /// interessa a quem separa peça; bloqueantes primeiro, depois o mais antigo.
    /// </summary>
    Task<IReadOnlyList<PartRequest>> FilaAsync(Guid tenantId, PartRequestStatus? status, Guid? osId, int limite,
        CancellationToken ct);

    /// <summary>Contagem de pedidos por OS para os cards do pátio (uma consulta, não uma por card).</summary>
    Task<IReadOnlyDictionary<Guid, PedidosDaOs>> ResumoPorOsAsync(Guid tenantId, IReadOnlyCollection<Guid> osIds,
        CancellationToken ct);

    /// <summary>
    /// Cria o pedido, publica <c>service_order.parts_requested</c> e, quando
    /// <see cref="PartRequestUrgency.Blocking"/>, pausa o apontamento de quem pediu e leva a OS a
    /// <c>WaitingParts</c> (T20/T22, RN-23) — tudo na mesma transação.
    /// </summary>
    Task<ResultadoDePedido> CriarAsync(NovoPedidoDePeca pedido, CancellationToken ct);

    /// <summary>
    /// Move o pedido no ciclo <c>Requested</c> → <c>Picked</c> → <c>Delivered</c> (ou
    /// <c>Cancelled</c>). O <c>Delivered</c> do ÚLTIMO pedido bloqueante aplica T25 e desbloqueia os
    /// itens; nos outros casos publica <c>service_order.parts_received</c> para o mecânico saber que
    /// a peça chegou.
    /// </summary>
    Task<ResultadoDePedido> AtualizarAsync(AtualizacaoDePedido pedido, CancellationToken ct);

    /// <summary>
    /// Pendura no pedido os ids e as informações do módulo <c>estoque</c> (reserva/baixa, item de
    /// compra, previsão, recado do fornecedor). Não muda status nem dispara evento. Commita.
    /// </summary>
    Task<bool> VincularEstoqueAsync(Guid tenantId, Guid pedidoId, Guid? stockMovementId, Guid? purchaseOrderItemId,
        DateOnly? previsao, string? notaDoFornecedor, CancellationToken ct);
}

/// <summary>Resumo dos pedidos de uma OS, para o card do pátio e a aba Execução.</summary>
/// <param name="Abertos">Pedidos <c>Requested</c> + <c>Picked</c>.</param>
/// <param name="Bloqueantes">Dos abertos, quantos são <c>Blocking</c> (é o que trava a OS).</param>
/// <param name="Total">Todos os pedidos já feitos na OS.</param>
public sealed record PedidosDaOs(int Abertos, int Bloqueantes, int Total)
{
    public static readonly PedidosDaOs Vazio = new(0, 0, 0);
}

/// <summary>Pedido de peça (API §9: <c>{pecaId?|descricao, quantidade, urgencia, quoteItemId?, previsao?}</c>).</summary>
/// <param name="TenantId">Oficina.</param>
/// <param name="OsId">OS que precisa da peça.</param>
/// <param name="SolicitanteId">Quem pediu.</param>
/// <param name="Papel">Papel de quem pediu — T20/T22 são aplicadas em nome dele (DOMINIO §3).</param>
/// <param name="SolicitanteNome">Nome para o histórico e a notificação.</param>
/// <param name="PecaId">Peça do catálogo, quando o mecânico souber o código.</param>
/// <param name="Descricao">Texto livre; obrigatório quando não há <paramref name="PecaId"/>.</param>
/// <param name="Quantidade">Quantidade pedida (&gt; 0).</param>
/// <param name="Urgencia">`Normal` ou `Blocking` (para o serviço).</param>
/// <param name="QuoteItemId">Item do orçamento que depende da peça.</param>
/// <param name="Previsao">Previsão de chegada informada já na abertura.</param>
/// <param name="Nota">Recado inicial ("qualquer marca serve").</param>
public sealed record NovoPedidoDePeca(
    Guid TenantId,
    Guid OsId,
    Guid SolicitanteId,
    UserRole? Papel,
    string? SolicitanteNome,
    Guid? PecaId = null,
    string? Descricao = null,
    decimal Quantidade = 1m,
    PartRequestUrgency Urgencia = PartRequestUrgency.Normal,
    Guid? QuoteItemId = null,
    DateOnly? Previsao = null,
    string? Nota = null);

/// <summary>Mudança de status do pedido (API §9: <c>{status, nota?}</c>).</summary>
public sealed record AtualizacaoDePedido(
    Guid TenantId,
    Guid PedidoId,
    PartRequestStatus Status,
    Guid AtorId,
    UserRole? Papel,
    string? AtorNome = null,
    string? Nota = null,
    DateOnly? Previsao = null);

/// <summary>
/// Resultado de uma ação de pedido de peça.
/// </summary>
/// <param name="Ok">Deu certo.</param>
/// <param name="Pedido">Pedido criado ou alterado.</param>
/// <param name="Transicao">Código da transição aplicada na OS (T20/T22/T25), quando houve.</param>
/// <param name="StatusDaOs">Status da OS depois da ação.</param>
/// <param name="ApontamentoPausado">O cronômetro de quem pediu foi pausado (RN-23).</param>
/// <param name="Erro">Erro de negócio; <c>null</c> quando <paramref name="Ok"/>.</param>
public sealed record ResultadoDePedido(
    bool Ok,
    PartRequest? Pedido,
    string? Transicao = null,
    ServiceOrderStatus? StatusDaOs = null,
    bool ApontamentoPausado = false,
    ExecucaoErro? Erro = null)
{
    public static ResultadoDePedido Falha(ExecucaoErro erro) => new(false, null, Erro: erro);
}
