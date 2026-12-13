using System.Text.Json;
using System.Text.Json.Serialization;
using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Uma sugestão do Radar: UM veículo, os sinais que as REGRAS detectaram nele e o texto pronto para
/// conversar com o dono (DOMINIO §2.13 e §5; RAD-01 a RAD-07).
///
/// Três coisas que esta entidade existe para garantir:
/// <list type="number">
///   <item><b>Evidência, não adivinhação.</b> <see cref="SignalsJson"/> guarda, para cada sinal, a
///   origem (<c>sourceEntityType</c>/<c>sourceEntityId</c>/<c>sourceDate</c>). O chip do cartão abre
///   essa origem — "OS #1180, 20/11/2025, 137.800 km". Sem isso o Radar seria palpite com cara de
///   sistema, e o mecânico desconfiaria na primeira vez que errasse.</item>
///   <item><b>A IA só redige.</b> <see cref="Priority"/> e <see cref="Score"/> saem das regras;
///   <see cref="Headline"/>, <see cref="Body"/> e <see cref="MessagePreview"/> podem vir do KyLLM ou
///   do fallback determinístico (<see cref="AiFallback"/>). A fila nunca fica vazia por falta de IA.</item>
///   <item><b>Pular é por usuário.</b> <see cref="SkippedByUserIds"/>, e não um status: a recepção
///   pular não tira a sugestão do comercial. Adiar e "não se aplica" valem para a oficina inteira.</item>
/// </list>
///
/// <see cref="MessagePreview"/> NÃO leva o rodapé de opt-out: ele é anexado no envio, pelo template
/// de <c>radar.matched</c> (<c>{{radar.sugestao}} Para não receber sugestões: {{link.optout}}</c>),
/// porque o link depende do token do cliente e não pode ser editado por quem revisa o texto.
/// </summary>
public class RadarSuggestion : TenantEntity
{
    /// <summary>Tamanho máximo da headline (DOMINIO §2.13; a IA recebe teto de 90 em IA.md §2).</summary>
    public const int TamanhoHeadline = 120;

    /// <summary>Teto do texto que vai ao cliente na prévia do Match (RAD-04).</summary>
    public const int TamanhoMensagemFinal = 1000;

    /// <summary>Teto do <see cref="MessagePreview"/> gerado (IA.md §2: 400 caracteres).</summary>
    public const int TamanhoMessagePreview = 400;

    /// <summary>Veículo da sugestão (<c>vehicles.id</c>, Guid solto — módulo <c>veiculos</c>).</summary>
    public Guid VehicleId { get; set; }

    /// <summary>Dono do veículo no momento da geração.</summary>
    public Guid CustomerId { get; set; }

    /// <summary>Lote que gerou a sugestão: é a semente do aleatório da pontuação e a chave do "gerar mais".</summary>
    public Guid BatchId { get; set; }

    public DateTime GeneratedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Maior faixa entre os sinais (DOMINIO §5.2).</summary>
    public RadarPriority Priority { get; set; } = RadarPriority.Low;

    /// <summary>Pontuação de DOMINIO §5.3 (base + extras + confiança + ticket − penalidades + aleatório).</summary>
    public int Score { get; set; }

    /// <summary>
    /// Sinais detectados, em JSON (<c>jsonb</c>): <c>[{code, priority, label, detail, sourceEntityType,
    /// sourceEntityId, sourceDate}]</c>. Use <see cref="Sinais"/>/<see cref="DefinirSinais"/>.
    /// </summary>
    public string SignalsJson { get; set; } = "[]";

    /// <summary>Título do cartão: "Civic 2008 de Sidney: hora do óleo e sem registro da correia".</summary>
    public string Headline { get; set; } = string.Empty;

    /// <summary>2–3 frases técnicas para o mecânico, citando datas e km.</summary>
    public string Body { get; set; } = string.Empty;

    /// <summary>Mensagem para o cliente, SEM o rodapé de opt-out (o sistema anexa no envio).</summary>
    public string MessagePreview { get; set; } = string.Empty;

    /// <summary>Serviços do catálogo que a sugestão propõe (marcáveis no Match).</summary>
    public Guid[] SuggestedServiceIds { get; set; } = [];

    /// <summary>Km projetado para hoje (RN-06); nulo quando não há base para projetar.</summary>
    public int? EstimatedKm { get; set; }

    /// <summary>Verdadeiro quando <see cref="EstimatedKm"/> é projeção — o texto diz "cerca de".</summary>
    public bool KmEstimated { get; set; }

    /// <summary>
    /// Dava para mandar WhatsApp <b>quando a sugestão nasceu</b>: cliente com telefone marcado como
    /// WhatsApp e consentimento de marketing naquele momento.
    ///
    /// <para>
    /// <b>É HISTÓRICO, e só isso.</b> Nenhuma decisão de agora sai daqui: o cartão, a prévia e o
    /// Match consultam o cliente DE AGORA pela regra única de
    /// <see cref="MareAuto.Domain.Common.ConsentimentoDeWhatsApp"/> — a mesma que o
    /// <c>NotificationDispatcher</c> aplica no envio. Quem lia esta coluna para decidir prometia
    /// "Match" a cliente que havia revogado o consentimento depois do lote da madrugada, e a
    /// mensagem morria suprimida no despachante (defeito visto em produção em 12/12/2026).
    /// </para>
    ///
    /// <para>
    /// O que ainda se faz com ela: o gerador escolhe em quais sugestões vale gastar IA no texto
    /// (<c>RadarGenerator</c>, <c>RadarTextService</c>) — não se paga token para escrever bonito uma
    /// mensagem que não pode ser mandada. Falso NUNCA exclui a sugestão (DOMINIO §5.1): o cartão
    /// vira "Registrar contato".
    /// </para>
    /// </summary>
    public bool Sendable { get; set; }

    public string? AiModel { get; set; }

    public int? AiTokens { get; set; }

    /// <summary>Texto veio do fallback determinístico — o cartão mostra o chip "Sugestão automática".</summary>
    public bool AiFallback { get; set; }

    public RadarSuggestionStatus Status { get; set; } = RadarSuggestionStatus.Queued;

    /// <summary>Quem já pulou (pular é por usuário — RAD-05).</summary>
    public Guid[] SkippedByUserIds { get; set; } = [];

    public int ShownCount { get; set; }

    public DateTime? FirstShownAt { get; set; }

    public DateTime? LastShownAt { get; set; }

    public Guid? DecidedById { get; set; }

    public DateTime? DecidedAt { get; set; }

    public NotApplicableReason? NotApplicableReason { get; set; }

    /// <summary>Detalhe do "não se aplica" (obrigatório em <c>Other</c>).</summary>
    public string? NotApplicableNote { get; set; }

    public DateTime? SnoozedUntil { get; set; }

    /// <summary>OS criada no Match (<c>Contact</c>, <c>Origin=Radar</c>).</summary>
    public Guid? ServiceOrderId { get; set; }

    /// <summary>Mensagem gerada no Match (<c>radar.matched</c>), quando houve envio.</summary>
    public Guid? OutboxMessageId { get; set; }

    /// <summary>Texto exatamente como a pessoa aprovou (auditoria do que o cliente recebeu).</summary>
    public string? FinalMessage { get; set; }

    /// <summary><c>GeneratedAt + RadarSuggestionTtlDays</c> (7).</summary>
    public DateTime ExpiresAt { get; set; } = DateTime.UtcNow.AddDays(7);

    // ───────────────────────── Comportamento ─────────────────────────

    /// <summary>Aparece no deck? Só <c>Queued</c> dentro da validade.</summary>
    public bool NaFila(DateTime agoraUtc) => Status == RadarSuggestionStatus.Queued && ExpiresAt > agoraUtc;

    /// <summary>Estado em que o Match ainda é permitido (DOMINIO §5.5).</summary>
    public bool PodeVirarMatch => Status is RadarSuggestionStatus.Queued or RadarSuggestionStatus.Snoozed;

    public bool PuladaPor(Guid? userId) => userId is { } id && SkippedByUserIds.Contains(id);

    /// <summary>Acrescenta o usuário em <see cref="SkippedByUserIds"/> (idempotente).</summary>
    public bool Pular(Guid userId)
    {
        if (SkippedByUserIds.Contains(userId)) return false;
        SkippedByUserIds = [.. SkippedByUserIds, userId];
        return true;
    }

    public bool DesfazerPular(Guid userId)
    {
        if (!SkippedByUserIds.Contains(userId)) return false;
        SkippedByUserIds = SkippedByUserIds.Where(id => id != userId).ToArray();
        return true;
    }

    /// <summary>Registra uma exibição (o front manda em lote — API §14 <c>/exibida</c>).</summary>
    public void RegistrarExibicao(DateTime agoraUtc, int vezes = 1)
    {
        if (vezes < 1) vezes = 1;
        ShownCount += vezes;
        FirstShownAt ??= agoraUtc;
        LastShownAt = agoraUtc;
    }

    /// <summary>Sinais desserializados de <see cref="SignalsJson"/> (lista vazia quando o JSON está quebrado).</summary>
    public IReadOnlyList<RadarSignal> Sinais()
    {
        if (string.IsNullOrWhiteSpace(SignalsJson)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<RadarSignal>>(SignalsJson, RadarSignal.Json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Grava os sinais e deriva <see cref="Priority"/> (maior faixa entre eles).</summary>
    public void DefinirSinais(IReadOnlyList<RadarSignal> sinais)
    {
        SignalsJson = JsonSerializer.Serialize(sinais, RadarSignal.Json);
        Priority = RadarSignal.MaiorFaixa(sinais);
    }

    /// <summary>Códigos dos sinais, para os cooldowns por sinal e o "não se aplica".</summary>
    public IReadOnlyList<string> CodigosDeSinal() => Sinais().Select(s => s.Code).Distinct().ToList();
}

/// <summary>
/// Um sinal detectado pelas regras (DOMINIO §5.2), com a ORIGEM que o chip de evidência abre.
/// É gravado dentro de <see cref="RadarSuggestion.SignalsJson"/> e vai ao prompt da IA como fato.
/// </summary>
/// <param name="Code">Código de DOMINIO §5.2 (ver <see cref="RadarSignalCodes"/>).</param>
/// <param name="Priority">Faixa do sinal.</param>
/// <param name="Label">Rótulo curto em pt-BR, ≤ 40 caracteres ("Último óleo há 11 meses").</param>
/// <param name="Detail">Complemento ("137.800 km em 20/11/2025").</param>
/// <param name="SourceEntityType">Entidade de origem (<c>MaintenancePlan</c>, <c>ServiceOrder</c>…).</param>
/// <param name="SourceEntityId">Id da origem, para a tela abrir a OS/ficha.</param>
/// <param name="SourceDate">Data do fato de origem.</param>
/// <param name="MaintenanceTypeId">Tipo de manutenção ligado (alimenta "já fiz fora" e os serviços sugeridos).</param>
/// <param name="SourceLabel">Como a origem se chama na tela ("OS #1180", "Checklist de freios").</param>
public sealed record RadarSignal(
    string Code,
    RadarPriority Priority,
    string Label,
    string? Detail = null,
    string? SourceEntityType = null,
    Guid? SourceEntityId = null,
    DateOnly? SourceDate = null,
    Guid? MaintenanceTypeId = null,
    string? SourceLabel = null)
{
    /// <summary>Teto do rótulo (DOMINIO §5.2) — o chip do cartão não cabe mais que isso.</summary>
    public const int TamanhoDoRotulo = 40;

    /// <summary>camelCase, igual ao resto da API (o JSON é lido pelo front como está).</summary>
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Maior faixa de uma lista (Crítica &gt; Alta &gt; Média &gt; Baixa); vazia = Baixa.</summary>
    public static RadarPriority MaiorFaixa(IReadOnlyList<RadarSignal> sinais) =>
        sinais.Count == 0 ? RadarPriority.Low : sinais.Min(s => s.Priority);

    /// <summary>Rótulo cortado no limite do chip, sem cortar no meio da palavra quando dá.</summary>
    public RadarSignal Normalizado() =>
        Label.Length <= TamanhoDoRotulo ? this : this with { Label = Cortar(Label) };

    private static string Cortar(string texto)
    {
        var limite = texto[..TamanhoDoRotulo];
        var espaco = limite.LastIndexOf(' ');
        return espaco > TamanhoDoRotulo / 2 ? limite[..espaco] : limite.TrimEnd();
    }
}

/// <summary>
/// Os 23 códigos de sinal de DOMINIO §5.2. Ficam aqui, e não em texto solto, porque três lugares
/// falam deles: a avaliação (que os cria), o filtro <c>?sinal=</c> de <c>GET /api/radar/fila</c> e o
/// cooldown de 180 dias por sinal do "não se aplica" (que casa por string no banco). Renomear um
/// código invalida os cooldowns já gravados — acrescentar, não.
/// </summary>
public static class RadarSignalCodes
{
    // Crítica — segurança
    public const string BrakePadsOverdue = "brake_pads_overdue";
    public const string TimingBeltOverdue = "timing_belt_overdue";
    public const string BrakeFluidOverdue = "brake_fluid_overdue";
    public const string TiresWorn = "tires_worn";
    public const string SafetyItemRejected = "safety_item_rejected";
    public const string SafetyChecklistReplace = "safety_checklist_replace";

    // Alta — mecânica vencida e relacionamento comercial
    public const string OilOverdue = "oil_overdue";
    public const string FiltersOverdue = "filters_overdue";
    public const string SparkPlugsOverdue = "spark_plugs_overdue";
    public const string BatteryAging = "battery_aging";
    public const string GeneralInspectionOverdue = "general_inspection_overdue";
    public const string RecommendedItemRejected = "recommended_item_rejected";
    public const string CustomerReactivation = "customer_reactivation";

    // Média — preventiva e oportunidade
    public const string PlanDueSoon = "plan_due_soon";
    public const string AlignmentOverdue = "alignment_overdue";
    public const string CoolantOverdue = "coolant_overdue";
    public const string TransmissionFluidOverdue = "transmission_fluid_overdue";
    public const string NoRecordHighKm = "no_record_high_km";
    public const string WarrantyExpiring = "warranty_expiring";
    public const string Seasonal = "seasonal";

    // Baixa — relacionamento
    public const string RelationshipTouch = "relationship_touch";
    public const string MileageStale = "mileage_stale";
    public const string ReviewRequest = "review_request";

    /// <summary>Os 23 códigos na ordem de DOMINIO §5.2.</summary>
    public static readonly IReadOnlyList<string> Todos =
    [
        BrakePadsOverdue, TimingBeltOverdue, BrakeFluidOverdue, TiresWorn, SafetyItemRejected, SafetyChecklistReplace,
        OilOverdue, FiltersOverdue, SparkPlugsOverdue, BatteryAging, GeneralInspectionOverdue, RecommendedItemRejected,
        CustomerReactivation,
        PlanDueSoon, AlignmentOverdue, CoolantOverdue, TransmissionFluidOverdue, NoRecordHighKm, WarrantyExpiring, Seasonal,
        RelationshipTouch, MileageStale, ReviewRequest,
    ];

    /// <summary>Faixa de cada código (DOMINIO §5.2) — a sugestão herda a maior entre os seus sinais.</summary>
    public static readonly IReadOnlyDictionary<string, RadarPriority> Faixas = new Dictionary<string, RadarPriority>
    {
        [BrakePadsOverdue] = RadarPriority.Critical,
        [TimingBeltOverdue] = RadarPriority.Critical,
        [BrakeFluidOverdue] = RadarPriority.Critical,
        [TiresWorn] = RadarPriority.Critical,
        [SafetyItemRejected] = RadarPriority.Critical,
        [SafetyChecklistReplace] = RadarPriority.Critical,
        [OilOverdue] = RadarPriority.High,
        [FiltersOverdue] = RadarPriority.High,
        [SparkPlugsOverdue] = RadarPriority.High,
        [BatteryAging] = RadarPriority.High,
        [GeneralInspectionOverdue] = RadarPriority.High,
        [RecommendedItemRejected] = RadarPriority.High,
        [CustomerReactivation] = RadarPriority.High,
        [PlanDueSoon] = RadarPriority.Medium,
        [AlignmentOverdue] = RadarPriority.Medium,
        [CoolantOverdue] = RadarPriority.Medium,
        [TransmissionFluidOverdue] = RadarPriority.Medium,
        [NoRecordHighKm] = RadarPriority.Medium,
        [WarrantyExpiring] = RadarPriority.Medium,
        [Seasonal] = RadarPriority.Medium,
        [RelationshipTouch] = RadarPriority.Low,
        [MileageStale] = RadarPriority.Low,
        [ReviewRequest] = RadarPriority.Low,
    };

    public static bool Existe(string? codigo) => codigo is not null && Faixas.ContainsKey(codigo);

    public static RadarPriority Faixa(string codigo) => Faixas.TryGetValue(codigo, out var f) ? f : RadarPriority.Low;
}
