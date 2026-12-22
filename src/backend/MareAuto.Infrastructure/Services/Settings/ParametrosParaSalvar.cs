namespace MareAuto.Infrastructure.Services.Settings;

/// <summary>
/// Corpo de <c>PUT /api/configuracoes/parametros</c> (API §3) e, ao mesmo tempo, o pedido que o
/// serviço recebe — um objeto só, para os 40 campos de DOMINIO §2.2 não serem digitados duas vezes.
///
/// TODO campo é nulável e <b>nulo significa "não mexer"</b>: a tela de Configurações tem quatro abas
/// que escrevem parâmetros (Atendimento, Radar, Mensagens e os gates de check-in), e cada uma salva
/// só o que mostra. Nulo como "não mexer" é o que permite isso sem a aba de Radar zerar o valor-hora.
///
/// Horas são texto <c>"HH:mm"</c> (o front usa <c>&lt;input type="time"&gt;</c>) e não
/// <c>TimeOnly</c>: o conversor do System.Text.Json serializaria <c>08:00:00</c>, que é outro texto
/// do que o front manda de volta. <c>"HH:mm:ss"</c> também é aceito na entrada.
/// </summary>
public sealed class ParametrosParaSalvar
{
    // ── Orçamento e garantia ──
    public int? QuoteValidityDays { get; init; }

    /// <summary>Lembrete ao cliente; <c>0</c> desliga (vira <c>null</c> em <c>TenantSettings</c>).</summary>
    public int? QuoteReminderHours { get; init; }
    public int? DefaultWarrantyDays { get; init; }
    public int? DefaultWarrantyKm { get; init; }

    // ── Gates de check-in / pronto ──
    public bool? RequireCheckInPhotos { get; init; }
    public int? MinCheckInPhotos { get; init; }
    public bool? RequireFullCheckIn { get; init; }
    public bool? RequireChecklistOnReady { get; init; }
    public bool? RequireAfterPhotoOnReady { get; init; }
    public int? ReadyNotCollectedWhatsAppHours { get; init; }

    // ── Manutenção preventiva ──
    public int? DefaultDailyKm { get; init; }
    public int? MaintenanceDueSoonDays { get; init; }
    public int? MaintenanceDueSoonKm { get; init; }
    public int? MaintenanceReminderDaysBefore { get; init; }

    // ── Janelas de envio ──
    public string? SendWindowStart { get; init; }
    public string? SendWindowEnd { get; init; }
    public string? ReactiveWindowEnd { get; init; }
    public string? TeamWindowStart { get; init; }
    public string? TeamWindowEnd { get; init; }
    public int? MarketingMaxPerCustomerPerWeek { get; init; }

    // ── Permissões por flag (REQUISITOS §3, marcador f) ──
    public bool? MechanicCanSendQuote { get; init; }
    public bool? MechanicCanDeliver { get; init; }
    public bool? MechanicSeesCustomerPhone { get; init; }

    // ── Radar ──
    public int? RadarDailyLimit { get; init; }
    public string? RadarBatchHour { get; init; }
    public int? RadarSuggestionTtlDays { get; init; }
    public int? RadarVehicleCooldownDays { get; init; }
    public int? RadarCustomerCooldownDays { get; init; }
    public int? RadarReentryAfterExpireDays { get; init; }

    /// <summary><c>Receptionist</c> ou <c>Sales</c> (DOMINIO §2.2).</summary>
    public string? RadarDefaultQueueRole { get; init; }
    public int? RadarContactNoReplyHours { get; init; }

    /// <summary>0 desliga o cancelamento automático da OS em Contato.</summary>
    public int? RadarContactAutoCancelDays { get; init; }

    // ── Comercial / financeiro ──
    /// <summary>Texto vazio apaga a URL.</summary>
    public string? GoogleReviewUrl { get; init; }
    public decimal? DefaultHourlyRate { get; init; }
    public decimal? MaxDiscountPercentWithoutApproval { get; init; }
    public decimal? DepositPercentForParts { get; init; }

    // ── Operação ──
    public int? StaleOsHours { get; init; }
    public bool? DailySummaryEnabled { get; init; }
    public int? DailySummaryHour { get; init; }
    public bool? WeeklySummaryEnabled { get; init; }
    public int? PromisedAtOverdueGraceMinutes { get; init; }
    public int? SurveyDelayHours { get; init; }
    public int? FollowUpDelayDays { get; init; }

    /// <summary>
    /// Prazo padrão da conta a pagar que nasce de um pedido de compra recebido (FIN-05). A oficina
    /// que negocia 30 ou 45 dias com o fornecedor ajusta aqui, em vez de corrigir cada conta.
    /// </summary>
    public int? PayableDefaultTermDays { get; init; }
}
