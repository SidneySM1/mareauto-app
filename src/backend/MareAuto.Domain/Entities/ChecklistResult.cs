using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Resposta de um item de checklist numa OS (DOMINIO §2.8). Uma linha por (OS, item) —
/// <c>UX(TenantId, ServiceOrderId, ChecklistItemId)</c>: responder de novo é UPSERT, não histórico.
/// Salvamento é por item (EXE-05): o mecânico responde com a mão suja, a rede cai, e o que já foi
/// marcado não se perde.
///
/// <see cref="AddedToQuoteItemId"/> guarda o item de orçamento que nasceu deste resultado (RN-25) —
/// é o que impede a tela de oferecer "Adicionar ao orçamento" duas vezes para o mesmo achado.
/// </summary>
public class ChecklistResult : TenantEntity
{
    public Guid ServiceOrderId { get; set; }

    public Guid ChecklistTemplateId { get; set; }

    public Guid ChecklistItemId { get; set; }

    public ChecklistState State { get; set; } = ChecklistState.NotChecked;

    public string? Note { get; set; }

    /// <summary>Pneus: indicador de desgaste (TWI) dentro do limite.</summary>
    public bool? TwiOk { get; set; }

    /// <summary>Pneus: pressão medida, em PSI.</summary>
    public short? PressurePsi { get; set; }

    public Guid? CheckedById { get; set; }

    public DateTime CheckedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Item de orçamento criado a partir deste achado (<c>quote_items.id</c>) — RN-25.</summary>
    public Guid? AddedToQuoteItemId { get; set; }

    /// <summary>Respondido (qualquer estado menos <c>NotChecked</c>) — é o que o gate de T23 conta.</summary>
    public bool Respondido => State != ChecklistState.NotChecked;

    /// <summary>Achado que vira orçamento (RN-25): atenção ou troca.</summary>
    public bool EhAchado => State is ChecklistState.Attention or ChecklistState.Replace;
}
