using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Stock;

/// <summary>
/// Rótulos pt-BR do estoque (DOMINIO §7). Ficam na Infrastructure porque os MOTIVOS dos movimentos
/// automáticos ("Reserva do pedido de peça da OS 1234") são gravados pelos serviços, que não
/// referenciam <c>MareAuto.API</c>. <c>Rotulos.Estoque.cs</c> delega para cá, e
/// <c>src/lib/labels/estoque.ts</c> espelha as mesmas palavras — repetir o <c>switch</c> em dois
/// lugares daria duas verdades para a mesma palavra.
/// </summary>
public static class EstoqueTextos
{
    public static string TipoDeMovimento(StockMovementType tipo) => tipo switch
    {
        StockMovementType.In => "Entrada",
        StockMovementType.Out => "Baixa",
        StockMovementType.Adjustment => "Ajuste",
        StockMovementType.Reservation => "Reserva",
        StockMovementType.ReservationRelease => "Liberação de reserva",
        StockMovementType.Return => "Devolução",
        _ => tipo.ToString(),
    };

    public static string StatusDeCompra(PurchaseOrderStatus status) => status switch
    {
        PurchaseOrderStatus.Draft => "Rascunho",
        PurchaseOrderStatus.Sent => "Enviado",
        PurchaseOrderStatus.PartiallyReceived => "Recebido em parte",
        PurchaseOrderStatus.Received => "Recebido",
        PurchaseOrderStatus.Cancelled => "Cancelado",
        _ => status.ToString(),
    };

    // ── Motivos dos movimentos automáticos (vão para `StockMovement.Reason`) ──
    //
    // Texto e não código: o extrato de movimentos é lido pelo estoquista, não por programa. O
    // número da OS entra no texto porque é por ele que a pessoa reconhece o carro.

    public static string MotivoDeReserva(int? osNumero) =>
        osNumero is { } n ? $"Reserva para a OS {n}" : "Reserva de pedido de peça";

    public static string MotivoDeBaixa(int? osNumero) =>
        osNumero is { } n ? $"Entrega da peça na OS {n}" : "Entrega de pedido de peça";

    public static string MotivoDeLiberacao(int? osNumero, bool cancelado) => (osNumero, cancelado) switch
    {
        ({ } n, true) => $"Pedido da OS {n} cancelado",
        ({ } n, false) => $"Baixa da reserva da OS {n}",
        (null, true) => "Pedido de peça cancelado",
        (null, false) => "Baixa da reserva",
    };

    public static string MotivoDeEntradaDeCompra(int compraNumero, string fornecedor) =>
        $"Compra #{compraNumero} · {fornecedor}";

    public const string MotivoDeInventario = "Contagem de inventário";

    /// <summary>"3 un.", "1,5 L" — quantidade sem zeros à direita inúteis, com a unidade da peça.</summary>
    public static string Quantidade(decimal quantidade, string? unidade)
    {
        var n = decimal.Round(quantidade, 3);
        var texto = (n == decimal.Truncate(n) ? decimal.Truncate(n) : n)
            .ToString(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
        return string.IsNullOrWhiteSpace(unidade) ? texto : $"{texto} {unidade}";
    }
}
