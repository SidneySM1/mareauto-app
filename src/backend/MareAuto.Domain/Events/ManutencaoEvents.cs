namespace MareAuto.Domain.Events;

/// <summary>
/// Eventos do módulo manutenção (PLANO §3.10). O envio de <c>maintenance.due</c> ao cliente é do
/// módulo <c>lembretes</c> (job <c>MaintenanceDueJob</c>, NOTIFICACOES §3): o manutenção só mantém
/// o <c>MaintenancePlan.Status</c> correto e expõe aqui o contrato do evento para o lembretes
/// publicar sem reinventar as variáveis do template.
/// </summary>
public static class ManutencaoEventKeys
{
    /// <summary>Manutenção preventiva vencendo/vencida — publicado pelo módulo <c>lembretes</c>.</summary>
    public const string MaintenanceDue = "maintenance.due";
}

/// <summary>
/// <c>maintenance.due</c>: um item do plano preventivo do veículo venceu (ou vence em
/// <c>MaintenanceReminderDaysBefore</c> dias). Marketing (RN-33): exige consentimento de marketing
/// e respeita <c>MarketingMaxPerCustomerPerWeek</c>; o template fecha com o link de opt-out.
/// Quem publica é o <c>MaintenanceDueJob</c> do módulo <c>lembretes</c>; a entidade de origem é o
/// <c>MaintenancePlan</c>, para o dedupe (<c>tenant|evento|plano|destino|canal</c>) valer por item.
/// </summary>
public sealed record MaintenanceDueEvent : DomainEvent
{
    public const string Key = ManutencaoEventKeys.MaintenanceDue;

    public MaintenanceDueEvent(
        Guid tenantId,
        Guid planoId,
        Guid customerId,
        Guid vehicleId,
        string tipoNome,
        string veiculoDescricao,
        string veiculoPlaca,
        int? proximoKm,
        DateOnly? proximoEm,
        string statusRotulo)
        : base(Key, tenantId, nameof(Entities.MaintenancePlan), planoId)
    {
        CustomerId = customerId;
        Variables = new Dictionary<string, object?>
        {
            ["manutencao.item"] = tipoNome,
            ["manutencao.proximoKm"] = proximoKm,
            ["manutencao.proximoEm"] = proximoEm?.ToString("dd/MM/yyyy"),
            ["manutencao.status"] = statusRotulo,
            ["veiculo.id"] = vehicleId,
            ["veiculo.modelo"] = veiculoDescricao,
            ["veiculo.placa"] = veiculoPlaca,
        };
    }
}
