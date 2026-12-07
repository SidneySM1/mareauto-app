using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Garantia de UM item entregue (DOMINIO §2.11; GAR-01). Nasce na entrega (T26) para cada item
/// aprovado e <c>Done</c> de tipo <c>Labor</c>, <c>Part</c> ou <c>ThirdParty</c>, com prazo e km
/// herdados do item → catálogo → <c>TenantSettings.DefaultWarrantyDays/Km</c> (RN-27).
///
/// É por ITEM e não por OS porque cada serviço tem garantia própria: pastilha de freio 90 dias,
/// retífica de motor 6 meses, peça fornecida pelo cliente nenhuma. A oficina edita prazo, km e
/// termos depois (<c>PUT /api/garantias/{id}</c>, <c>garantia.editar</c>) e pode anular com motivo.
///
/// Todos os vínculos para fora do módulo são Guid solto, sem navegação: <see cref="ServiceOrderId"/> e
/// <see cref="ClaimedInServiceOrderId"/> (módulo <c>os</c>), <see cref="QuoteItemId"/> (módulo
/// <c>orcamento</c>), <see cref="VehicleId"/> (<c>veiculos</c>) e <see cref="CustomerId"/>
/// (<c>clientes</c>). É o que deixa este módulo compilar isolado (PLANO §3); as FKs entram na
/// migration única do integrador.
/// </summary>
public class ServiceWarranty : TenantEntity
{
    /// <summary>OS que executou o serviço (a origem da garantia).</summary>
    public Guid ServiceOrderId { get; set; }

    /// <summary>
    /// Item do orçamento que gerou a garantia. É a CHAVE DE IDEMPOTÊNCIA da geração em T26:
    /// <c>UX(TenantId, QuoteItemId)</c> garante uma garantia por item mesmo que a entrega rode duas
    /// vezes (reentrega de T28, retry do job).
    /// </summary>
    public Guid QuoteItemId { get; set; }

    public Guid VehicleId { get; set; }
    public Guid CustomerId { get; set; }

    /// <summary>Descrição do item como o cliente leu no orçamento ("Pastilhas de freio dianteiras").</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Data da entrega.</summary>
    public DateOnly StartsAt { get; set; }

    /// <summary>Fim do prazo; nulo quando a garantia é só por km.</summary>
    public DateOnly? EndsAt { get; set; }

    /// <summary>Km de saída na entrega.</summary>
    public int StartKm { get; set; }

    /// <summary>Km limite; nulo quando a garantia é só por data.</summary>
    public int? EndKm { get; set; }

    /// <summary>Condições específicas deste item (texto livre que entra no termo e no link do cliente).</summary>
    public string? Terms { get; set; }

    public WarrantyStatus Status { get; set; } = WarrantyStatus.Active;

    /// <summary>Obrigatório ao anular (<c>Status=Void</c>) — API §12; ActivityLog com destaque.</summary>
    public string? VoidReason { get; set; }

    /// <summary>
    /// OS de retorno em garantia (<c>Origin=Warranty</c>). Preenchida quando o retorno é ABERTO e o
    /// <see cref="Status"/> só vai a <c>Claimed</c> quando esse retorno é ENTREGUE (RN-28): entre os
    /// dois momentos a garantia continua vigente, porque o conserto ainda não aconteceu.
    /// </summary>
    public Guid? ClaimedInServiceOrderId { get; set; }

    /// <summary>Quando o aviso <c>warranty.expiring</c> saiu (dedupe 1×/garantia — NOTIFICACOES §5).</summary>
    public DateTime? ExpiringNotifiedAt { get; set; }

    // ───────────────────────── Regras de leitura (sem banco) ─────────────────────────

    /// <summary>Venceu por data em <paramref name="hoje"/>?</summary>
    public bool VenceuPorData(DateOnly hoje) => EndsAt is { } fim && hoje > fim;

    /// <summary>Venceu por km com o odômetro atual do veículo?</summary>
    public bool VenceuPorKm(int? kmAtual) => EndKm is { } limite && kmAtual is { } km && km > limite;

    /// <summary>
    /// RN-27 — "expira na primeira condição atingida". Só decide sobre garantia <c>Active</c>:
    /// <c>Claimed</c> e <c>Void</c> são estados finais que o tempo não desfaz.
    /// </summary>
    public bool DeveExpirar(DateOnly hoje, int? kmAtual) =>
        Status == WarrantyStatus.Active && (VenceuPorData(hoje) || VenceuPorKm(kmAtual));

    /// <summary>
    /// Dias que faltam para o fim do prazo (negativo quando já passou); nulo em garantia só por km —
    /// e é só o prazo que vira aviso, porque o km depende do cliente aparecer para atualizar.
    /// </summary>
    public int? DiasParaVencer(DateOnly hoje) => EndsAt is { } fim ? fim.DayNumber - hoje.DayNumber : null;

    /// <summary>Vigente e vencendo em até <paramref name="dias"/> dias (base do <c>warranty.expiring</c>).</summary>
    public bool ExpirandoEm(DateOnly hoje, int dias) =>
        Status == WarrantyStatus.Active && DiasParaVencer(hoje) is { } faltam && faltam >= 0 && faltam <= dias;

    /// <summary>Retorno ABERTO e ainda não entregue: a tela mostra "retorno em andamento".</summary>
    public bool RetornoEmAberto => ClaimedInServiceOrderId is not null && Status == WarrantyStatus.Active;
}
