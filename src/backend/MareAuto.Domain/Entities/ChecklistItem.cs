using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Item de um modelo de checklist (DOMINIO §2.8). O que transforma inspeção em venda são os dois
/// vínculos opcionais: <see cref="MaintenanceTypeId"/> (plano preventivo — RN-29/RN-30) e
/// <see cref="SuggestedCatalogItemId"/> (serviço do catálogo). Com um deles, responder
/// <c>Attention</c>/<c>Replace</c> habilita "Adicionar ao orçamento" (RN-25) e o resultado alimenta
/// os sinais do Radar.
///
/// <see cref="TirePosition"/> existe porque pneu é o único item que se repete por posição e tem dois
/// dados extras (TWI e pressão); o front mostra o controle específico quando o campo vem preenchido.
/// </summary>
public class ChecklistItem : TenantEntity
{
    public Guid TemplateId { get; set; }

    public ChecklistTemplate? Template { get; set; }

    public string Label { get; set; } = string.Empty;

    /// <summary>Agrupador na tela ("Freios", "Pneus", "Fluidos"); nulo = sem grupo.</summary>
    public string? Group { get; set; }

    public int SortOrder { get; set; }

    /// <summary>Tipo de manutenção preventiva (<c>maintenance_types.id</c>) — Guid solto (PLANO §3).</summary>
    public Guid? MaintenanceTypeId { get; set; }

    /// <summary>Serviço do catálogo sugerido ao adicionar ao orçamento (<c>service_catalog_items.id</c>).</summary>
    public Guid? SuggestedCatalogItemId { get; set; }

    /// <summary>Posição do pneu: <c>FL</c>, <c>FR</c>, <c>RL</c>, <c>RR</c>, <c>SPARE</c>; nulo nos demais itens.</summary>
    public string? TirePosition { get; set; }

    /// <summary>Posições válidas de <see cref="TirePosition"/> (DOMINIO §2.8).</summary>
    public static readonly string[] PosicoesDePneu = ["FL", "FR", "RL", "RR", "SPARE"];

    /// <summary>Item de pneu: a tela acrescenta TWI (sulco no limite) e pressão em PSI.</summary>
    public bool EhPneu => !string.IsNullOrWhiteSpace(TirePosition);

    /// <summary>Tem para onde virar orçamento (RN-25).</summary>
    public bool PodeVirarOrcamento => MaintenanceTypeId is not null || SuggestedCatalogItemId is not null;
}
