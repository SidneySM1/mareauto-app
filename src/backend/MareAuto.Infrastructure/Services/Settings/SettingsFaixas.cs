using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Integrations;

namespace MareAuto.Infrastructure.Services.Settings;

/// <summary>
/// Faixas aceitas de cada parâmetro de <c>TenantSettings</c> (DOMINIO §2.2; API §3 — "validação de
/// faixas: <c>RadarDailyLimit</c> 10–100 etc."). Puro: nenhuma dependência de banco, para o teste
/// exercitar as 40 faixas sem subir contexto.
///
/// Por que faixa e não só "maior que zero": estes números viram mensagem no WhatsApp do cliente e
/// lote de Radar. <c>RadarDailyLimit = 5000</c> compila, salva e no dia seguinte a oficina manda
/// 5 mil mensagens — o teto é regra de negócio, não capricho de validação.
/// </summary>
public static class SettingsFaixas
{
    /// <summary>Uma faixa inteira: <c>[Min, Max]</c> com o rótulo que entra na mensagem de erro.</summary>
    public sealed record Faixa(int Min, int Max, string Rotulo, string? Nota = null);

    /// <summary>Limite de mensagens que o Radar dispara por dia (API §3).</summary>
    public const int RadarDailyLimitMin = 10;
    public const int RadarDailyLimitMax = 100;

    /// <summary>Tamanho máximo de cada termo (API §3).</summary>
    public const int MaxTermo = 8000;

    /// <summary>Quantos chips de queixa a tela de entrada aguenta (API §3).</summary>
    public const int MaxChips = 20;
    public const int MaxTamanhoDoChip = 40;

    /// <summary>Papéis que podem receber a fila do Radar (DOMINIO §2.2).</summary>
    public static readonly IReadOnlyList<UserRole> PapeisDeFilaDoRadar = [UserRole.Receptionist, UserRole.Sales];

    /// <summary>Campo (camelCase, como vem no JSON) → faixa.</summary>
    public static readonly IReadOnlyDictionary<string, Faixa> Inteiros = new Dictionary<string, Faixa>(StringComparer.Ordinal)
    {
        ["quoteValidityDays"] = new(1, 90, "Validade do orçamento (dias)"),
        ["quoteReminderHours"] = new(0, 168, "Lembrete do orçamento (horas)", "0 desliga o lembrete."),
        ["defaultWarrantyDays"] = new(0, 1095, "Garantia padrão (dias)"),
        ["defaultWarrantyKm"] = new(0, 200_000, "Garantia padrão (km)"),
        ["minCheckInPhotos"] = new(1, 12, "Mínimo de fotos no check-in"),
        ["readyNotCollectedWhatsAppHours"] = new(1, 336, "Aviso de pronto não retirado (horas)"),
        ["defaultDailyKm"] = new(1, 1000, "Km por dia estimado"),
        ["maintenanceDueSoonDays"] = new(1, 180, "Vence em breve (dias)"),
        ["maintenanceDueSoonKm"] = new(100, 20_000, "Vence em breve (km)"),
        ["maintenanceReminderDaysBefore"] = new(0, 90, "Antecedência do lembrete de manutenção (dias)"),
        ["marketingMaxPerCustomerPerWeek"] = new(0, 10, "Teto de mensagens por cliente na semana", "0 desliga as mensagens de marketing."),
        ["radarDailyLimit"] = new(RadarDailyLimitMin, RadarDailyLimitMax, "Sugestões do Radar por dia"),
        ["radarSuggestionTtlDays"] = new(1, 60, "Validade da sugestão (dias)"),
        ["radarVehicleCooldownDays"] = new(0, 365, "Carência do veículo (dias)"),
        ["radarCustomerCooldownDays"] = new(0, 365, "Carência do cliente (dias)"),
        ["radarReentryAfterExpireDays"] = new(0, 365, "Reentrada após expirar (dias)"),
        ["radarContactNoReplyHours"] = new(1, 720, "Alerta de contato sem retorno (horas)"),
        ["radarContactAutoCancelDays"] = new(0, 365, "Cancelar contato sem retorno (dias)", "0 desliga o cancelamento automático."),
        ["staleOsHours"] = new(1, 720, "OS parada (horas)"),
        ["dailySummaryHour"] = new(0, 23, "Hora do resumo diário"),
        ["promisedAtOverdueGraceMinutes"] = new(0, 480, "Tolerância do prazo (minutos)"),
        ["surveyDelayHours"] = new(1, 168, "Pesquisa após a entrega (horas)"),
        ["followUpDelayDays"] = new(1, 60, "\"Tudo certo?\" após a entrega (dias)"),
        ["payableDefaultTermDays"] = new(0, 180, "Prazo do fornecedor (dias)"),
    };

    /// <summary>Campo → faixa decimal (dinheiro e percentual).</summary>
    public static readonly IReadOnlyDictionary<string, (decimal Min, decimal Max, string Rotulo)> Decimais =
        new Dictionary<string, (decimal, decimal, string)>(StringComparer.Ordinal)
        {
            ["defaultHourlyRate"] = (0m, 100_000m, "Valor da hora de mão de obra"),
            ["maxDiscountPercentWithoutApproval"] = (0m, 100m, "Desconto máximo sem aprovação (%)"),
            ["depositPercentForParts"] = (0m, 100m, "Sinal para peças (%)"),
        };

    /// <summary>
    /// Confere tudo que veio preenchido e devolve campo → mensagem (corpo do <c>400 validacao</c>).
    /// Vazio = passou. Campo nulo é "não mexer" e não é validado.
    /// </summary>
    public static Dictionary<string, string> Validar(ParametrosParaSalvar p)
    {
        var erros = new Dictionary<string, string>(StringComparer.Ordinal);

        Inteiro(erros, "quoteValidityDays", p.QuoteValidityDays);
        Inteiro(erros, "quoteReminderHours", p.QuoteReminderHours);
        Inteiro(erros, "defaultWarrantyDays", p.DefaultWarrantyDays);
        Inteiro(erros, "defaultWarrantyKm", p.DefaultWarrantyKm);
        Inteiro(erros, "minCheckInPhotos", p.MinCheckInPhotos);
        Inteiro(erros, "readyNotCollectedWhatsAppHours", p.ReadyNotCollectedWhatsAppHours);
        Inteiro(erros, "defaultDailyKm", p.DefaultDailyKm);
        Inteiro(erros, "maintenanceDueSoonDays", p.MaintenanceDueSoonDays);
        Inteiro(erros, "maintenanceDueSoonKm", p.MaintenanceDueSoonKm);
        Inteiro(erros, "maintenanceReminderDaysBefore", p.MaintenanceReminderDaysBefore);
        Inteiro(erros, "marketingMaxPerCustomerPerWeek", p.MarketingMaxPerCustomerPerWeek);
        Inteiro(erros, "radarDailyLimit", p.RadarDailyLimit);
        Inteiro(erros, "radarSuggestionTtlDays", p.RadarSuggestionTtlDays);
        Inteiro(erros, "radarVehicleCooldownDays", p.RadarVehicleCooldownDays);
        Inteiro(erros, "radarCustomerCooldownDays", p.RadarCustomerCooldownDays);
        Inteiro(erros, "radarReentryAfterExpireDays", p.RadarReentryAfterExpireDays);
        Inteiro(erros, "radarContactNoReplyHours", p.RadarContactNoReplyHours);
        Inteiro(erros, "radarContactAutoCancelDays", p.RadarContactAutoCancelDays);
        Inteiro(erros, "staleOsHours", p.StaleOsHours);
        Inteiro(erros, "dailySummaryHour", p.DailySummaryHour);
        Inteiro(erros, "promisedAtOverdueGraceMinutes", p.PromisedAtOverdueGraceMinutes);
        Inteiro(erros, "surveyDelayHours", p.SurveyDelayHours);
        Inteiro(erros, "followUpDelayDays", p.FollowUpDelayDays);
        Inteiro(erros, "payableDefaultTermDays", p.PayableDefaultTermDays);

        Decimal(erros, "defaultHourlyRate", p.DefaultHourlyRate);
        Decimal(erros, "maxDiscountPercentWithoutApproval", p.MaxDiscountPercentWithoutApproval);
        Decimal(erros, "depositPercentForParts", p.DepositPercentForParts);

        var inicioCliente = Hora(erros, "sendWindowStart", p.SendWindowStart);
        var fimCliente = Hora(erros, "sendWindowEnd", p.SendWindowEnd);
        var fimReativa = Hora(erros, "reactiveWindowEnd", p.ReactiveWindowEnd);
        var inicioEquipe = Hora(erros, "teamWindowStart", p.TeamWindowStart);
        var fimEquipe = Hora(erros, "teamWindowEnd", p.TeamWindowEnd);
        Hora(erros, "radarBatchHour", p.RadarBatchHour);

        // As comparações só valem quando os DOIS lados vieram no mesmo PUT; a tela manda o par junto.
        if (inicioCliente is { } ic && fimCliente is { } fc && ic >= fc)
            erros["sendWindowEnd"] = "O fim da janela do cliente precisa ser depois do início.";
        if (fimCliente is { } fc2 && fimReativa is { } fr && fr < fc2)
            erros["reactiveWindowEnd"] = "A janela reativa precisa terminar junto ou depois da janela normal.";
        if (inicioEquipe is { } ie && fimEquipe is { } fe && ie >= fe)
            erros["teamWindowEnd"] = "O fim da janela da equipe precisa ser depois do início.";

        if (p.RadarDefaultQueueRole is { Length: > 0 } papel && LerPapelDaFila(papel) is null)
            erros["radarDefaultQueueRole"] = "A fila do Radar só pode ir para Recepção ou Comercial.";

        if (p.GoogleReviewUrl is { Length: > 0 } url)
        {
            if (url.Trim().Length > 500)
                erros["googleReviewUrl"] = "O link de avaliação ficou longo demais (máximo 500 caracteres).";
            else if (GuardaDeUrl.Validar(url) is { Ok: false } v)
                erros["googleReviewUrl"] = v.Mensagem!;
        }

        return erros;
    }

    /// <summary>
    /// Papel da fila do Radar vindo do corpo, sem diferenciar maiúsculas (o mesmo critério do
    /// <c>ExecucaoMapas.Enum</c> dos outros módulos); nulo quando é outro papel ou texto desconhecido.
    /// A validação e a gravação usam ESTA função — se cada uma lesse o papel do seu jeito, uma
    /// aprovaria o que a outra ignora, e o campo "salvaria" sem mudar.
    /// </summary>
    public static UserRole? LerPapelDaFila(string? valor) =>
        Enum.TryParse<UserRole>(valor, ignoreCase: true, out var papel)
        && Enum.IsDefined(papel)
        && PapeisDeFilaDoRadar.Contains(papel)
            ? papel
            : null;

    /// <summary>Hora "HH:mm" (ou "HH:mm:ss") → <see cref="TimeOnly"/>; nulo quando não veio ou é inválida.</summary>
    public static TimeOnly? LerHora(string? valor) =>
        TimeOnly.TryParse(valor, System.Globalization.CultureInfo.InvariantCulture, out var h) ? h : null;

    /// <summary>Hora em texto no formato que o front manda e recebe.</summary>
    public static string Escrever(TimeOnly hora) => hora.ToString("HH\\:mm", System.Globalization.CultureInfo.InvariantCulture);

    private static void Inteiro(Dictionary<string, string> erros, string campo, int? valor)
    {
        if (valor is not { } v || !Inteiros.TryGetValue(campo, out var faixa)) return;
        if (v < faixa.Min || v > faixa.Max)
            erros[campo] = $"{faixa.Rotulo}: use um número entre {faixa.Min} e {faixa.Max}." +
                           (faixa.Nota is { Length: > 0 } n ? $" {n}" : string.Empty);
    }

    private static void Decimal(Dictionary<string, string> erros, string campo, decimal? valor)
    {
        if (valor is not { } v || !Decimais.TryGetValue(campo, out var faixa)) return;
        if (v < faixa.Min || v > faixa.Max)
            erros[campo] = $"{faixa.Rotulo}: use um valor entre {faixa.Min:0.##} e {faixa.Max:0.##}.";
    }

    private static TimeOnly? Hora(Dictionary<string, string> erros, string campo, string? valor)
    {
        if (valor is null || valor.Length == 0) return null;
        var hora = LerHora(valor);
        if (hora is null) erros[campo] = "Hora inválida. Use o formato 08:00.";
        return hora;
    }
}
