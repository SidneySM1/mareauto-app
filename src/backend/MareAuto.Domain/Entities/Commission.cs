using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Comissão de um mecânico por item executado (DOMINIO §2.17; FIN-04). Uma linha por
/// <see cref="QuoteItemId"/>: é essa granularidade que permite ao mecânico conferir item a item de
/// onde veio o valor, e é a chave de idempotência do cálculo na entrega.
///
/// Regras que moram no serviço, não aqui: a comissão é só sobre MÃO DE OBRA (peça e taxa não geram),
/// <c>ThirdParty</c> é EXCLUÍDO (RN-20 — o serviço não foi feito pela equipe), item <c>Skipped</c>
/// não conta (RN-24) e o percentual sai do catálogo (<c>ServiceCatalogItem.CommissionPercent</c>) ou,
/// na falta, do próprio usuário (<c>AppUser.DefaultCommissionPercent</c>).
///
/// Vínculos para fora do módulo são Guid solto (PLANO §3): <see cref="UserId"/>,
/// <see cref="ServiceOrderId"/>, <see cref="QuoteItemId"/>.
/// </summary>
public class Commission : TenantEntity
{
    /// <summary>Mecânico que recebe (<c>app_users.id</c>).</summary>
    public Guid UserId { get; set; }

    public Guid ServiceOrderId { get; set; }

    /// <summary>Item que gerou a comissão; nulo só numa linha lançada à mão.</summary>
    public Guid? QuoteItemId { get; set; }

    /// <summary>Descrição do item na data do cálculo (o catálogo pode mudar depois).</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Valor do item que serve de base (mão de obra aprovada e executada).</summary>
    public decimal BaseAmount { get; set; }

    public decimal Percent { get; set; }

    public decimal Amount { get; set; }

    /// <summary><c>AAAA-MM</c> do fechamento, pelo mês da ENTREGA (é quando a comissão nasce).</summary>
    public string Period { get; set; } = string.Empty;

    public CommissionStatus Status { get; set; } = CommissionStatus.Pending;

    /// <summary>Quando o período foi fechado como pago.</summary>
    public DateTime? PaidAt { get; set; }

    /// <summary>Quem fechou o período (G/O/F).</summary>
    public Guid? ClosedById { get; set; }

    /// <summary>Entrega que originou a linha — a data que define o <see cref="Period"/>.</summary>
    public DateTime? DeliveredAt { get; set; }

    /// <summary><c>AAAA-MM</c> de uma data (sempre invariante: é chave, não texto de tela).</summary>
    public static string PeriodoDe(DateTime data) => data.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Verdadeiro quando o texto está no formato <c>AAAA-MM</c> com mês válido.</summary>
    public static bool PeriodoValido(string? periodo) =>
        periodo is { Length: 7 } p && p[4] == '-'
        && int.TryParse(p[..4], out var ano) && ano is >= 2000 and <= 2999
        && int.TryParse(p[5..], out var mes) && mes is >= 1 and <= 12;

    /// <summary>
    /// Recalcula <see cref="Amount"/> de <see cref="BaseAmount"/> × <see cref="Percent"/>. Único
    /// lugar que faz a conta, para serviço, seed e teste arredondarem igual.
    /// </summary>
    public decimal RecalcularValor()
    {
        Amount = Math.Round(BaseAmount * Percent / 100m, 2, MidpointRounding.AwayFromZero);
        return Amount;
    }
}
