using MareAuto.API.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Stock;

namespace MareAuto.API.Endpoints.Estoque;

/// <summary>
/// Entidade/registro do serviço → DTO de API §17. Num lugar só para as cinco abas e as três rotas de
/// compra nunca montarem a mesma linha de dois jeitos diferentes. Rótulos sempre de
/// <see cref="Rotulos"/> (o front não traduz enum).
/// </summary>
internal static class EstoqueMapas
{
    internal static SaldoResponse Saldo(SaldoDePeca s) => new(
        s.PecaId, s.Sku, s.Nome, s.Unidade,
        s.Saldo, s.Reservado, s.Disponivel, s.Minimo, s.Localizacao,
        s.CustoMedio, s.PrecoVenda, s.AbaixoDoMinimo, s.AComprar,
        s.FornecedorPreferidoId, s.FornecedorPreferido, s.Ativa,
        Rotulos.QuantidadeDePeca(s.Saldo, s.Unidade));

    /// <summary>Saldo montado direto da peça (resposta de um movimento, que já tem a entidade em mão).</summary>
    internal static SaldoResponse Saldo(Part p, string? fornecedor = null)
    {
        var disponivel = p.SaldoDisponivel;
        var abaixo = p.MinStockQuantity is > 0m && disponivel < p.MinStockQuantity;
        return new SaldoResponse(
            p.Id, p.Sku, p.Name, p.Unit,
            p.StockQuantity, p.ReservedQuantity, disponivel, p.MinStockQuantity, p.Location,
            p.AverageCost, p.SalePrice, abaixo,
            abaixo ? p.MinStockQuantity!.Value - disponivel : 0m,
            p.PreferredSupplierId, fornecedor, p.IsActive,
            Rotulos.QuantidadeDePeca(p.StockQuantity, p.Unit));
    }

    internal static ResumoDeEstoqueResponse Resumo(ResumoDeEstoque r) =>
        new(r.Pecas, r.AbaixoDoMinimo, r.ValorEmEstoque, r.Reservado);

    internal static MovimentoResponse Movimento(MovimentoComContexto m)
    {
        var mov = m.Movimento;
        return new MovimentoResponse(
            mov.Id, mov.PartId, m.PecaNome, m.PecaSku, m.PecaUnidade,
            mov.Type, Rotulos.TipoDeMovimento(mov.Type),
            mov.Quantity, mov.QuantidadeAbsoluta,
            Rotulos.QuantidadeDePeca(mov.QuantidadeAbsoluta, m.PecaUnidade),
            mov.UnitCost, mov.Valor, mov.BalanceAfter, mov.ReservedAfter,
            mov.ServiceOrderId, m.OsNumero, mov.PurchaseOrderId, m.CompraNumero, mov.PartRequestId,
            mov.Reason, mov.ActorId, m.AtorNome, mov.CreatedAt);
    }

    /// <summary>Movimento recém-criado, com a peça que o serviço devolveu (sem nova consulta).</summary>
    internal static MovimentoResponse Movimento(StockMovement mov, Part peca, int? osNumero = null,
        int? compraNumero = null, string? atorNome = null) =>
        Movimento(new MovimentoComContexto(mov, peca.Name, peca.Sku, peca.Unit, osNumero, compraNumero, atorNome));

    internal static ItemDeCompraResponse Item(PurchaseOrderItem i, string unidade, string? sku) => new(
        i.Id, i.PartId, sku, i.Description, unidade,
        i.Quantity, i.ReceivedQuantity, i.Pendente, i.UnitCost, i.Total, i.Recebido, i.PartRequestId);

    internal static CompraResponse Compra(PurchaseOrder c, string fornecedor, int? osNumero,
        IReadOnlyDictionary<Guid, (string Unidade, string Sku)> pecas, DateOnly hoje,
        string? telefone = null, bool temWhatsApp = false)
    {
        var dias = c.ExpectedAt is { } previsao ? previsao.DayNumber - hoje.DayNumber : (int?)null;
        var atrasada = c.EstaAberto && dias is < 0;

        return new CompraResponse(
            c.Id, c.Number, c.SupplierId, fornecedor,
            c.Status, Rotulos.StatusDeCompra(c.Status),
            c.ExpectedAt, Rotulos.PrevisaoDeCompra(dias), atrasada,
            c.ServiceOrderId, osNumero, c.Total, c.Notes,
            PurchaseService.PercentRecebido(c),
            c.SentAt, c.ReceivedAt, c.CancelledAt, c.CancelReason,
            c.PodeEditarItens, c.Status == PurchaseOrderStatus.Draft, c.EstaAberto, c.PodeCancelar,
            c.CreatedAt,
            c.Items.OrderBy(i => i.SortOrder)
                .Select(i =>
                {
                    var info = i.PartId is { } id && pecas.TryGetValue(id, out var p) ? p : ("UN", (string?)null);
                    return Item(i, info.Item1, info.Item2);
                })
                .ToList(),
            telefone,
            temWhatsApp);
    }

    internal static ResumoDeComprasResponse Resumo(ResumoDeCompras r) => new(r.Abertas, r.Atrasadas, r.TotalAberto);

    /// <summary>
    /// Linha da fila de pedidos de peça. As três flags de ação (<c>podeSeparar</c>,
    /// <c>podeEntregar</c>, <c>precisaComprar</c>) são calculadas AQUI, no servidor, porque é aqui
    /// que se conhece o saldo e a reserva — o front não deve recalcular a regra de disponibilidade.
    /// </summary>
    internal static PedidoDeEstoqueResponse Pedido(PartRequest p, int? osNumero, Part? peca, decimal reservado,
        string? solicitante, string? veiculo, string? placa, string? cliente)
    {
        var unidade = peca?.Unit ?? "UN";
        var disponivel = peca is null ? (decimal?)null : peca.SaldoDisponivel;
        var faltaReservar = Math.Max(0m, p.Quantity - reservado);

        // Texto livre não tem saldo onde reservar: o pedido anda no ciclo igual, só sem movimento.
        var temSaldo = peca is null || disponivel >= faltaReservar;

        return new PedidoDeEstoqueResponse(
            p.Id, p.ServiceOrderId, osNumero, p.PartId, peca?.Sku, p.Description,
            p.Quantity, Rotulos.QuantidadeDePeca(p.Quantity, unidade),
            p.Urgency, Rotulos.UrgenciaDePedido(p.Urgency), p.Urgency == PartRequestUrgency.Blocking,
            p.Status, Rotulos.StatusDePedido(p.Status),
            p.ExpectedAt, p.SupplierNote,
            veiculo, placa, cliente,
            p.RequestedById == Guid.Empty ? null : p.RequestedById, solicitante,
            p.CreatedAt,
            peca?.StockQuantity, disponivel, reservado,
            PodeSeparar: p.Status == PartRequestStatus.Requested && temSaldo,
            PodeEntregar: p.EstaAberto && (peca is null || peca.StockQuantity >= p.Quantity),
            PrecisaComprar: peca is not null && p.EstaAberto && !temSaldo);
    }

    internal static ReposicaoResponse Reposicao(SugestaoDeReposicao s) => new(
        s.PecaId, s.Sku, s.Nome, s.Unidade,
        s.Saldo, s.Reservado, s.Disponivel, s.Minimo,
        s.Sugerido, Rotulos.QuantidadeDePeca(s.Sugerido, s.Unidade),
        s.PedidosAbertos, s.EmCompra, s.TemPedidoBloqueante,
        s.CustoMedio,
        s.CustoMedio is { } custo ? Math.Round(custo * s.Sugerido, 2, MidpointRounding.AwayFromZero) : null,
        s.FornecedorPreferidoId, s.FornecedorPreferido);
}
