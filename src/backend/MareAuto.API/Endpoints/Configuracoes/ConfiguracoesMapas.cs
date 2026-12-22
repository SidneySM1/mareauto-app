using MareAuto.API.Common;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Services.Settings;
using MareAuto.Infrastructure.Services.Storage;

namespace MareAuto.API.Endpoints.Configuracoes;

/// <summary>
/// Entidade → DTO num lugar só. As horas saem como <c>"HH:mm"</c> (e não <c>"08:00:00"</c>, que é o
/// que o conversor de <c>TimeOnly</c> escreveria): é o formato que o <c>&lt;input type="time"&gt;</c>
/// do front manda de volta, e ida e volta precisam bater para "salvar sem mexer em nada" não gerar
/// diferença.
/// </summary>
public static class ConfiguracoesMapas
{
    /// <summary>Variáveis aceitas nos termos (as mesmas dos templates de mensagem — NOTIFICACOES §2).</summary>
    public static readonly IReadOnlyList<string> VariaveisDoTermo =
    [
        "{{oficina.nome}}", "{{oficina.telefone}}",
        "{{cliente.nome}}", "{{cliente.primeiroNome}}",
        "{{veiculo.marca}}", "{{veiculo.modelo}}", "{{veiculo.versao}}", "{{veiculo.placa}}",
        "{{veiculo.ano}}", "{{veiculo.km}}",
        "{{os.numero}}", "{{os.total}}",
    ];

    public static ConfiguracoesResponse Tudo(
        Tenant oficina,
        TenantSettings s,
        IReadOnlyList<string> chips,
        DisponibilidadeResponse disponibilidade,
        PermissoesDaTelaResponse permissoes) =>
        new(
            Oficina(oficina),
            Modulos(s),
            Parametros(s),
            new TermosResponse(s.CheckInTermText, s.DeliveryTermText),
            chips,
            disponibilidade,
            permissoes,
            VariaveisDoTermo);

    /// <summary>
    /// O <c>logoUrl</c> sai como a ROTA do sistema, montada a partir da chave guardada no banco
    /// (<see cref="EnderecoDeArquivo"/>). Devolver o que está gravado era o que fazia a tela
    /// funcionar no disco e quebrar no S3, onde o upload devolve URL pré-assinada de uma hora.
    /// </summary>
    public static OficinaResponse Oficina(Tenant t) => new(
        t.Name,
        t.TradeName,
        t.Document,
        t.Phone,
        t.Email,
        EnderecoDeArquivo.Estavel(t.LogoUrl),
        t.Timezone,
        t.Slug,
        new EnderecoResponse(t.Street, t.Number, t.Complement, t.District, t.City, t.State, t.ZipCode));

    public static ModulosResponse Modulos(TenantSettings s) => new(
        s.StockEnabled,
        s.FinanceEnabled,
        s.CommissionEnabled,
        s.SurveyEnabled,
        s.RadarEnabled,
        s.MultiBranchEnabled,
        s.TiersEnabled,
        s.CustomerTiersEnabled,
        s.TeamLevelsEnabled);

    public static ParametrosResponse Parametros(TenantSettings s) => new(
        s.QuoteValidityDays,
        s.QuoteReminderHours,
        s.DefaultWarrantyDays,
        s.DefaultWarrantyKm,
        s.RequireCheckInPhotos,
        s.MinCheckInPhotos,
        s.RequireFullCheckIn,
        s.RequireChecklistOnReady,
        s.RequireAfterPhotoOnReady,
        s.ReadyNotCollectedWhatsAppHours,
        s.DefaultDailyKm,
        s.MaintenanceDueSoonDays,
        s.MaintenanceDueSoonKm,
        s.MaintenanceReminderDaysBefore,
        SettingsFaixas.Escrever(s.SendWindowStart),
        SettingsFaixas.Escrever(s.SendWindowEnd),
        SettingsFaixas.Escrever(s.ReactiveWindowEnd),
        SettingsFaixas.Escrever(s.TeamWindowStart),
        SettingsFaixas.Escrever(s.TeamWindowEnd),
        s.MarketingMaxPerCustomerPerWeek,
        s.MechanicCanSendQuote,
        s.MechanicCanDeliver,
        s.MechanicSeesCustomerPhone,
        s.RadarDailyLimit,
        SettingsFaixas.Escrever(s.RadarBatchHour),
        s.RadarSuggestionTtlDays,
        s.RadarVehicleCooldownDays,
        s.RadarCustomerCooldownDays,
        s.RadarReentryAfterExpireDays,
        s.RadarDefaultQueueRole.ToString(),
        s.RadarContactNoReplyHours,
        s.RadarContactAutoCancelDays,
        s.GoogleReviewUrl,
        s.DefaultHourlyRate,
        s.MaxDiscountPercentWithoutApproval,
        s.DepositPercentForParts,
        s.StaleOsHours,
        s.DailySummaryEnabled,
        s.DailySummaryHour,
        s.WeeklySummaryEnabled,
        s.PromisedAtOverdueGraceMinutes,
        s.SurveyDelayHours,
        s.FollowUpDelayDays,
        s.PayableDefaultTermDays);

    public static BaiaResponse Baia(Bay b) => new(b.Id, b.Name, b.Type, Rotulos.TipoDeBaia(b.Type), b.IsActive, b.SortOrder);

    public static HorarioResponse Horario(WorkingHours h) => new(
        h.DayOfWeek,
        Rotulos.DiaDaSemana(h.DayOfWeek),
        h.IsClosed,
        h.OpensAt is { } a ? SettingsFaixas.Escrever(a) : null,
        h.ClosesAt is { } f ? SettingsFaixas.Escrever(f) : null,
        h.BreakStart is { } i ? SettingsFaixas.Escrever(i) : null,
        h.BreakEnd is { } fim ? SettingsFaixas.Escrever(fim) : null,
        h.MinutosAbertos());
}
