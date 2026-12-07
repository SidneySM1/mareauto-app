using MareAuto.Domain.Entities;

namespace MareAuto.Domain.Events;

/// <summary>
/// Eventos do módulo <c>estoque</c> (NOTIFICACOES §3). São DOIS, e só um nasce aqui:
///
/// <list type="table">
///   <item><term><c>stock.below_minimum</c></term><description><b>Deste módulo</b>, publicado pelo
///   <c>StockBelowMinimumJob</c> quando o saldo disponível de uma peça fica abaixo do mínimo. Record:
///   <see cref="StockBelowMinimumEvent"/>. Destinatários Estoquista + Gerente, canais IA e WG, dedupe
///   de 1440 min POR PEÇA — e é por isso que <c>EntityType</c>/<c>EntityId</c> são
///   <c>Part</c>/<c>partId</c>: a chave de dedupe do despachante é
///   <c>{tenant}|{evento}|{entidade}:{id}|{destino}|{canal}</c> (NOTIFICACOES §5). Trocar a entidade
///   por <c>StockMovement</c> daria um id novo a cada movimento e a oficina receberia o mesmo aviso
///   dez vezes por dia.</description></item>
///   <item><term><c>service_order.parts_received</c></term><description><b>NÃO é publicado por este
///   módulo.</b> Quem publica é o <c>execucao</c>, dentro de
///   <c>IPartRequestService.AtualizarAsync(status: Delivered)</c> — ou a transição T25, quando era o
///   último pedido bloqueante. O estoque CHAMA aquele serviço ao entregar a peça e ao receber a
///   compra, e é assim que o evento sai uma vez só, com a OS já no status certo. Escrever
///   <c>PartRequest.Status</c> na mão aqui deixaria a OS parada em "aguardando peças" para sempre,
///   sem nenhum erro aparecendo.</description></item>
/// </list>
/// </summary>
public static class EstoqueEventKeys
{
    /// <summary>Saldo disponível abaixo do mínimo (EST-02). Publicado pelo job do módulo.</summary>
    public const string BelowMinimum = "stock.below_minimum";

    /// <summary>
    /// Peça entregue ao mecânico. Chave do módulo <c>execucao</c> (<c>OsEventKeys.PartsReceived</c>),
    /// repetida aqui só para documentar que o estoque a dispara INDIRETAMENTE, pelo
    /// <c>IPartRequestService</c>.
    /// </summary>
    public const string PartsReceived = "service_order.parts_received";

    /// <summary>Entidade do evento de mínimo e do <c>ActivityLog</c> de saldo: a PEÇA (dedupe por peça).</summary>
    public const string EntidadePeca = nameof(Part);

    /// <summary><c>ActivityLog.entityType</c> do movimento de estoque.</summary>
    public const string EntidadeMovimento = nameof(StockMovement);

    /// <summary><c>ActivityLog.entityType</c> do pedido de compra.</summary>
    public const string EntidadeCompra = nameof(PurchaseOrder);

    /// <summary>Deep link do sino: a aba Saldos, já filtrada no que está abaixo do mínimo.</summary>
    public const string LinkDosSaldos = "/estoque?aba=saldos&abaixoDoMinimo=true";

    /// <summary>Deep link da lista de compras.</summary>
    public const string LinkDasCompras = "/estoque/compras";

    /// <summary>Todas as chaves que o módulo publica, direta ou indiretamente.</summary>
    public static readonly string[] Todas = [BelowMinimum, PartsReceived];
}

/// <summary>
/// <c>stock.below_minimum</c> (EST-02): o saldo DISPONÍVEL (físico − reservado) de uma peça caiu
/// abaixo do mínimo cadastrado. Vai para o sino do Estoquista/Gerente e para o grupo da oficina.
///
/// Variáveis do template semeado (NOTIFICACOES §4): <c>{{peca.nome}}</c>, <c>{{peca.saldo}}</c> e
/// <c>{{peca.minimo}}</c> — "Pastilha de freio dianteira com 2 un. (mínimo 4)".
///
/// <c>peca.saldo</c> é o DISPONÍVEL, não o físico: a peça reservada para o carro que está no elevador
/// não serve para o próximo cliente, e avisar com o número físico faria o estoquista olhar a
/// prateleira, ver as peças lá e ignorar o alerta.
/// </summary>
public sealed record StockBelowMinimumEvent : DomainEvent
{
    public const string Key = EstoqueEventKeys.BelowMinimum;

    /// <param name="peca">Peça com saldo disponível abaixo do mínimo.</param>
    public StockBelowMinimumEvent(Part peca)
        : base(Key, peca.TenantId, EstoqueEventKeys.EntidadePeca, peca.Id)
    {
        Variables = new Dictionary<string, object?>
        {
            ["peca.nome"] = peca.Name,
            ["peca.sku"] = peca.Sku,
            // Disponível (físico − reservado), que é o número de decisão de quem compra.
            ["peca.saldo"] = peca.SaldoDisponivel,
            ["peca.minimo"] = peca.MinStockQuantity ?? 0m,
            ["peca.unidade"] = peca.Unit,
            ["peca.localizacao"] = peca.Location ?? string.Empty,
            [DomainEventKeys.Link] = EstoqueEventKeys.LinkDosSaldos,
        };
    }
}
