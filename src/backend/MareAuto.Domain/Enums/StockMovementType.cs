namespace MareAuto.Domain.Enums;

/// <summary>
/// Tipo de movimento de estoque (DOMINIO §7; EST-01). O SINAL da quantidade vem do tipo, e é o tipo
/// que decide SOBRE QUAL saldo o movimento age — saldo físico ou reservado:
///
/// <list type="table">
///   <item><term><see cref="In"/></term><description>entrada (+ físico). <b>O único que recalcula o
///   custo médio ponderado</b>, e só quando traz custo unitário.</description></item>
///   <item><term><see cref="Out"/></term><description>baixa (− físico) ao entregar a peça ao
///   mecânico. Sai pelo custo médio vigente; não mexe no custo médio.</description></item>
///   <item><term><see cref="Adjustment"/></term><description>ajuste de inventário (± físico, o
///   delta da contagem). Não mexe no custo médio: ninguém sabe a que preço a peça "apareceu", e
///   ponderar por um custo inventado contaminaria preço de peça e comissão.</description></item>
///   <item><term><see cref="Reservation"/></term><description>reserva (+ reservado) de um pedido de
///   peça do pátio. O físico não muda: a peça continua na prateleira, só não está mais
///   livre.</description></item>
///   <item><term><see cref="ReservationRelease"/></term><description>liberação da reserva
///   (− reservado), por entrega ou cancelamento do pedido.</description></item>
///   <item><term><see cref="Return"/></term><description>devolução à prateleira (+ físico): o
///   mecânico não usou a peça. Volta pelo MESMO custo médio com que saiu — ponderar de novo contaria
///   o custo duas vezes e subiria o preço de uma peça que nunca foi comprada outra
///   vez.</description></item>
/// </list>
/// </summary>
public enum StockMovementType
{
    In,
    Out,
    Adjustment,
    Reservation,
    ReservationRelease,
    Return,
}
