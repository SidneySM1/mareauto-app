using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Flags de módulo e parâmetros da oficina (DOMINIO §2.2) — um registro por tenant.
/// Os padrões aqui são os da tabela; textos "semeados" (termos, chips) são preenchidos pelo
/// <c>SeedData.ProvisionarTenantAsync</c>.
/// </summary>
public class TenantSettings : TenantEntity
{
    // ── Módulos (REQUISITOS §1) ──
    public bool StockEnabled { get; set; } = false;
    public bool FinanceEnabled { get; set; } = false;
    /// <summary>Exige Financeiro.</summary>
    public bool CommissionEnabled { get; set; } = false;
    public bool SurveyEnabled { get; set; } = true;
    public bool RadarEnabled { get; set; } = true;
    /// <summary>Filiais (P2).</summary>
    public bool MultiBranchEnabled { get; set; } = false;

    /// <summary>
    /// Prazo padrão, em dias, da conta a pagar que nasce de um pedido de compra recebido (FIN-05).
    /// NÃO se usa o <c>ExpectedAt</c> do pedido para isso: aquilo é previsão de ENTREGA, não prazo
    /// de pagamento. 28 dias é o costume de fornecedor de peça; a conta fica editável depois.
    ///
    /// <para>Não é flag de módulo — quem liga e desliga contas a pagar é <see cref="FinanceEnabled"/>,
    /// uma chave só, para o dono não ter uma segunda para errar em Configurações.</para>
    /// </summary>
    public int PayableDefaultTermDays { get; set; } = 28;

    // ── Níveis (NIVEIS.md) ──
    // Três chaves e não uma: a oficina pode querer só o lado do cliente (o caso comum), só o da
    // equipe, ou nenhum. `TiersEnabled` é a chave geral do módulo; as outras duas escolhem os lados.
    /// <summary>Módulo `niveis` ligado. Desligado, a palavra "nível" não aparece em lugar nenhum.</summary>
    public bool TiersEnabled { get; set; } = false;

    /// <summary>Escada do cliente + marca Cliente+ (exige <see cref="TiersEnabled"/>).</summary>
    public bool CustomerTiersEnabled { get; set; } = true;

    /// <summary>Níveis da equipe (exige <see cref="TiersEnabled"/>).</summary>
    public bool TeamLevelsEnabled { get; set; } = true;

    /// <summary>
    /// Mural de ranking da equipe visível a todos. **Opt-in, desligado** (NIVEIS §3.4): ranking
    /// exposto costuma render mais atrito do que melhoria. Desligado, cada um vê o próprio número e
    /// só Dono e Gerente veem o dos outros.
    /// </summary>
    public bool TeamRankingPublic { get; set; } = false;

    // ── Orçamento e garantia ──
    public int QuoteValidityDays { get; set; } = 7;
    /// <summary>Lembrete ao cliente; <c>null</c> = desligado.</summary>
    public int? QuoteReminderHours { get; set; } = 24;
    public int DefaultWarrantyDays { get; set; } = 90;
    public int DefaultWarrantyKm { get; set; } = 5000;

    // ── Gates de check-in / pronto ──
    public bool RequireCheckInPhotos { get; set; } = false;
    public int MinCheckInPhotos { get; set; } = 4;
    public bool RequireFullCheckIn { get; set; } = false;
    public bool RequireChecklistOnReady { get; set; } = false;
    public bool RequireAfterPhotoOnReady { get; set; } = false;
    /// <summary>Depois a cada 3 dias, máx. 3.</summary>
    public int ReadyNotCollectedWhatsAppHours { get; set; } = 48;

    // ── Manutenção preventiva ──
    /// <summary>Projeção quando não há média.</summary>
    public int DefaultDailyKm { get; set; } = 40;
    public int MaintenanceDueSoonDays { get; set; } = 30;
    public int MaintenanceDueSoonKm { get; set; } = 1000;
    public int MaintenanceReminderDaysBefore { get; set; } = 15;

    // ── Janelas de envio (fuso do tenant) ──
    public TimeOnly SendWindowStart { get; set; } = new(8, 0);
    public TimeOnly SendWindowEnd { get; set; } = new(20, 0);
    public TimeOnly ReactiveWindowEnd { get; set; } = new(22, 0);
    public TimeOnly TeamWindowStart { get; set; } = new(7, 0);
    public TimeOnly TeamWindowEnd { get; set; } = new(21, 0);
    /// <summary>Radar + preventiva + aniversário.</summary>
    public int MarketingMaxPerCustomerPerWeek { get; set; } = 3;

    // ── Permissões por flag (REQUISITOS §3, marcador f) ──
    public bool MechanicCanSendQuote { get; set; } = true;
    public bool MechanicCanDeliver { get; set; } = false;
    public bool MechanicSeesCustomerPhone { get; set; } = true;

    // ── Textos ──
    public string DeliveryTermText { get; set; } = string.Empty;
    public string CheckInTermText { get; set; } = string.Empty;
    /// <summary>jsonb: <c>["Barulho","Freio",…]</c>.</summary>
    public string? ComplaintChipsJson { get; set; }

    // ── Radar ──
    /// <summary>10–100.</summary>
    public int RadarDailyLimit { get; set; } = 30;
    public TimeOnly RadarBatchHour { get; set; } = new(3, 0);
    public int RadarSuggestionTtlDays { get; set; } = 7;
    /// <summary>Após Match.</summary>
    public int RadarVehicleCooldownDays { get; set; } = 30;
    /// <summary>Após qualquer mensagem de marketing.</summary>
    public int RadarCustomerCooldownDays { get; set; } = 15;
    public int RadarReentryAfterExpireDays { get; set; } = 14;
    /// <summary><c>Receptionist</c> ou <c>Sales</c>.</summary>
    public UserRole RadarDefaultQueueRole { get; set; } = UserRole.Receptionist;
    public int RadarContactNoReplyHours { get; set; } = 72;
    /// <summary>0 desliga.</summary>
    public int RadarContactAutoCancelDays { get; set; } = 30;

    // ── Comercial / financeiro ──
    /// <summary>NPS ≥ 9.</summary>
    public string? GoogleReviewUrl { get; set; }
    public decimal DefaultHourlyRate { get; set; } = 120.00m;
    public decimal MaxDiscountPercentWithoutApproval { get; set; } = 10m;
    /// <summary>Sinal; 0 = não exige.</summary>
    public decimal DepositPercentForParts { get; set; } = 0m;

    // ── Operação ──
    public int StaleOsHours { get; set; } = 48;
    public bool DailySummaryEnabled { get; set; } = true;
    public int DailySummaryHour { get; set; } = 19;
    public bool WeeklySummaryEnabled { get; set; } = false;
    public int PromisedAtOverdueGraceMinutes { get; set; } = 30;
    public int SurveyDelayHours { get; set; } = 24;
    /// <summary>"Tudo certo?"</summary>
    public int FollowUpDelayDays { get; set; } = 3;
}
