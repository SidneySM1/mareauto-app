using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.API.Common;

/// <summary>
/// Rótulos pt-BR do Radar (DOMINIO §7), espelhados em <c>src/lib/labels/radar.ts</c>. Partial de
/// <see cref="Rotulos"/> — o arquivo principal é da fundação.
///
/// O rótulo do SINAL é o único que não vem de um enum: ele descreve uma REGRA (DOMINIO §5.2), e a
/// tela precisa dele em dois lugares onde não há sinal gravado — o filtro por tipo de sinal
/// (<c>?sinal=</c>) e a lista de regras para revisar (<c>/regras/alertas</c>). Por isso a tabela
/// vive aqui, ao lado dos outros rótulos, e não dentro do avaliador.
/// </summary>
public static partial class Rotulos
{
    public static string RadarPrioridade(RadarPriority prioridade) => prioridade switch
    {
        RadarPriority.Critical => "Crítica",
        RadarPriority.High => "Alta",
        RadarPriority.Medium => "Média",
        RadarPriority.Low => "Baixa",
        _ => prioridade.ToString(),
    };

    public static string RadarSituacao(RadarSuggestionStatus status) => status switch
    {
        RadarSuggestionStatus.Queued => "Na fila",
        RadarSuggestionStatus.Matched => "Match",
        RadarSuggestionStatus.Snoozed => "Adiada",
        RadarSuggestionStatus.NotApplicable => "Não se aplica",
        RadarSuggestionStatus.Expired => "Expirada",
        _ => status.ToString(),
    };

    public static string RadarMotivo(NotApplicableReason motivo) => motivo switch
    {
        NotApplicableReason.DoneElsewhere => "Já fez em outro lugar",
        NotApplicableReason.VehicleSold => "Vendeu o carro",
        NotApplicableReason.WrongData => "Dado errado",
        NotApplicableReason.CustomerDeclined => "Cliente pediu para não receber",
        NotApplicableReason.Other => "Outro motivo",
        _ => motivo.ToString(),
    };

    /// <summary>Nome do sinal em pt-BR (DOMINIO §5.2), para filtros e alertas de regra.</summary>
    public static string RadarSinal(string codigo) => codigo switch
    {
        RadarSignalCodes.BrakePadsOverdue => "Pastilhas de freio vencidas",
        RadarSignalCodes.TimingBeltOverdue => "Correia dentada vencida ou sem registro",
        RadarSignalCodes.BrakeFluidOverdue => "Fluido de freio vencido",
        RadarSignalCodes.TiresWorn => "Pneu gasto",
        RadarSignalCodes.SafetyItemRejected => "Item de segurança recusado",
        RadarSignalCodes.SafetyChecklistReplace => "Checklist de segurança pedindo troca",
        RadarSignalCodes.OilOverdue => "Óleo vencido",
        RadarSignalCodes.FiltersOverdue => "Filtros vencidos",
        RadarSignalCodes.SparkPlugsOverdue => "Velas vencidas",
        RadarSignalCodes.BatteryAging => "Bateria antiga",
        RadarSignalCodes.GeneralInspectionOverdue => "Revisão geral vencida",
        RadarSignalCodes.RecommendedItemRejected => "Serviço recomendado recusado",
        RadarSignalCodes.CustomerReactivation => "Cliente para reativar",
        RadarSignalCodes.PlanDueSoon => "Preventiva perto do prazo",
        RadarSignalCodes.AlignmentOverdue => "Alinhamento vencido",
        RadarSignalCodes.CoolantOverdue => "Arrefecimento vencido",
        RadarSignalCodes.TransmissionFluidOverdue => "Óleo de câmbio vencido",
        RadarSignalCodes.NoRecordHighKm => "Sem registro com km alto",
        RadarSignalCodes.WarrantyExpiring => "Garantia vencendo",
        RadarSignalCodes.Seasonal => "Sazonal",
        RadarSignalCodes.RelationshipTouch => "Contato de relacionamento",
        RadarSignalCodes.MileageStale => "Km sem atualização",
        RadarSignalCodes.ReviewRequest => "Pedido de avaliação",
        _ => codigo,
    };

    /// <summary>Origem do sinal como o chip de evidência mostra (DOMINIO §5.2, coluna "Origem").</summary>
    public static string RadarOrigem(string? entidade) => entidade switch
    {
        nameof(MaintenancePlan) => "Plano preventivo",
        nameof(ChecklistResult) => "Checklist",
        nameof(QuoteItem) => "Orçamento",
        nameof(ServiceWarranty) => "Garantia",
        nameof(ServiceOrder) => "Ordem de serviço",
        nameof(SatisfactionSurvey) => "Pesquisa de satisfação",
        nameof(Vehicle) => "Veículo",
        nameof(Customer) => "Cliente",
        _ => "Histórico",
    };
}
