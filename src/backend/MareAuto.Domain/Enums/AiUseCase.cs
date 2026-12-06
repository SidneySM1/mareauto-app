namespace MareAuto.Domain.Enums;

/// <summary>Caso de uso de IA (DOMINIO §7, IA.md §1). Da fundação porque <c>IKyLlmClient</c> o recebe.</summary>
public enum AiUseCase
{
    Radar,
    RadarRegenerate,
    Diagnosis,
    QuoteSuggest,
    MessageDraft,
    SurveyClassify,
    MaintenanceSchedule,
    Test,
}
