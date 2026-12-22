using MareAuto.Domain.Enums;

namespace MareAuto.API.Endpoints.Configuracoes;

// Nomes de campo e de rota vêm de API.md §3; os parâmetros são os de DOMINIO §2.2, em camelCase.
// O FRONT JÁ TIPA ESTE CONTRATO em `src/lib/api/types.ts` (ConfiguracoesResponse, OficinaConfig,
// TenantParametros, TermosConfig, ModulosFlags) e o `useSettings` da fundação consome `GET
// /api/configuracoes` desde a Fase 0 — este arquivo tem de casar campo a campo com aquele, não o
// contrário. Campos ACRESCENTADOS (`disponibilidade`, `permissoes`, `variaveisDoTermo`) são
// aditivos: o TypeScript ignora o que não declara, e a tela de Configurações os usa.

// ─────────────────────────────── Leitura ───────────────────────────────

/// <summary><c>GET /api/configuracoes</c> — tudo em uma chamada (API §3; leitura liberada a todos).</summary>
public sealed record ConfiguracoesResponse(
    OficinaResponse Oficina,
    ModulosResponse Modulos,
    ParametrosResponse Parametros,
    TermosResponse Termos,
    IReadOnlyList<string> ChipsQueixa,
    DisponibilidadeResponse Disponibilidade,
    PermissoesDaTelaResponse Permissoes,
    IReadOnlyList<string> VariaveisDoTermo);

/// <summary>Aba Oficina.</summary>
public sealed record OficinaResponse(
    string Nome,
    string? NomeFantasia,
    string? Cnpj,
    string? Telefone,
    string? Email,
    string? LogoUrl,
    string Timezone,
    string Slug,
    EnderecoResponse Endereco);

public sealed record EnderecoResponse(
    string? Logradouro,
    string? Numero,
    string? Complemento,
    string? Bairro,
    string? Cidade,
    string? Uf,
    string? Cep);

/// <summary>As seis flags de REQUISITOS §1 — as mesmas chaves do <c>PUT …/modulos</c> e do <c>/me</c>.</summary>
public sealed record ModulosResponse(
    bool Estoque,
    bool Financeiro,
    bool Comissao,
    bool Pesquisa,
    bool Radar,
    bool Filiais,
    bool Niveis,
    bool NiveisCliente,
    bool NiveisEquipe);

/// <summary>Parâmetros de <c>TenantSettings</c> (DOMINIO §2.2) menos as flags de módulo.</summary>
public sealed record ParametrosResponse(
    int QuoteValidityDays,
    int? QuoteReminderHours,
    int DefaultWarrantyDays,
    int DefaultWarrantyKm,
    bool RequireCheckInPhotos,
    int MinCheckInPhotos,
    bool RequireFullCheckIn,
    bool RequireChecklistOnReady,
    bool RequireAfterPhotoOnReady,
    int ReadyNotCollectedWhatsAppHours,
    int DefaultDailyKm,
    int MaintenanceDueSoonDays,
    int MaintenanceDueSoonKm,
    int MaintenanceReminderDaysBefore,
    string SendWindowStart,
    string SendWindowEnd,
    string ReactiveWindowEnd,
    string TeamWindowStart,
    string TeamWindowEnd,
    int MarketingMaxPerCustomerPerWeek,
    bool MechanicCanSendQuote,
    bool MechanicCanDeliver,
    bool MechanicSeesCustomerPhone,
    int RadarDailyLimit,
    string RadarBatchHour,
    int RadarSuggestionTtlDays,
    int RadarVehicleCooldownDays,
    int RadarCustomerCooldownDays,
    int RadarReentryAfterExpireDays,
    string RadarDefaultQueueRole,
    int RadarContactNoReplyHours,
    int RadarContactAutoCancelDays,
    string? GoogleReviewUrl,
    decimal DefaultHourlyRate,
    decimal MaxDiscountPercentWithoutApproval,
    decimal DepositPercentForParts,
    int StaleOsHours,
    bool DailySummaryEnabled,
    int DailySummaryHour,
    bool WeeklySummaryEnabled,
    int PromisedAtOverdueGraceMinutes,
    int SurveyDelayHours,
    int FollowUpDelayDays,
    int PayableDefaultTermDays);

public sealed record TermosResponse(string TermoCheckIn, string TermoEntrega);

/// <summary>
/// Quais abas têm serviço no ar. Sem isto a tela descobriria que o módulo vizinho não subiu só pelo
/// erro da primeira chamada — e a aba abriria em branco em vez de explicar.
/// </summary>
public sealed record DisponibilidadeResponse(bool Baias, bool Checklists, bool Manutencao);

/// <summary>O que ESTE usuário pode fazer na tela (REQUISITOS §3): módulos é só do Dono.</summary>
public sealed record PermissoesDaTelaResponse(bool Editar, bool Modulos);

// ─────────────────────────────── Escrita ───────────────────────────────
//
// Os corpos de oficina/módulos/parâmetros são os records de
// `MareAuto.Infrastructure.Services.Settings` (OficinaParaSalvar, ModulosParaSalvar,
// ParametrosParaSalvar): 40 campos nuláveis escritos uma vez só, em vez de um DTO de API idêntico
// ao pedido do serviço e os dois caindo fora de sincronia no primeiro campo novo.

/// <summary><c>PUT /api/configuracoes/termos</c>: <c>{termoCheckIn, termoEntrega}</c> (≤ 8000 cada).</summary>
public sealed record TermosBody(string? TermoCheckIn, string? TermoEntrega, bool? RestaurarPadrao);

/// <summary><c>PUT /api/configuracoes/chips-queixa</c>: lista final de chips (≤ 20).</summary>
public sealed record ChipsBody(IReadOnlyList<string>? Chips, bool? RestaurarPadrao);

/// <summary>Resposta das gravações: o estado novo + avisos não bloqueantes.</summary>
public sealed record SalvoResponse(ConfiguracoesResponse Configuracoes, IReadOnlyList<string> Avisos);

// ─────────────────────────────── Baias e horários ───────────────────────────────

/// <summary>Baia na tela de Configurações; <c>nome</c>/<c>tipo</c> também servem ao <c>BaiaResumo</c> do front.</summary>
public sealed record BaiaResponse(Guid Id, string Nome, BayType Tipo, string TipoRotulo, bool Ativa, int Ordem);

/// <summary>Um dia do horário de funcionamento.</summary>
public sealed record HorarioResponse(
    int DiaSemana,
    string DiaRotulo,
    bool Fechado,
    string? Abre,
    string? Fecha,
    string? AlmocoInicio,
    string? AlmocoFim,
    int MinutosAbertos);

/// <summary><c>PUT /api/configuracoes/horarios</c>: os dias a gravar (1 a 7).</summary>
public sealed record HorariosBody(IReadOnlyList<MareAuto.Infrastructure.Services.Settings.HorarioParaSalvar>? Dias);

/// <summary>Resposta de <c>PUT /api/configuracoes/horarios</c>.</summary>
public sealed record HorariosSalvosResponse(IReadOnlyList<HorarioResponse> Horarios, IReadOnlyList<string> Avisos);

/// <summary>Resposta de baia salva/removida, com os avisos ("foi desativada porque tem histórico").</summary>
public sealed record BaiaSalvaResponse(BaiaResponse? Baia, bool Removida, IReadOnlyList<string> Avisos);

/// <summary>Resposta de "restaurar padrão" das baias e horários.</summary>
public sealed record RestaurarAgendaResponse(
    int BaiasCriadas,
    int DiasCriados,
    IReadOnlyList<BaiaResponse> Baias,
    IReadOnlyList<HorarioResponse> Horarios);

// ─────────────────────────────── Checklists ───────────────────────────────
//
// Os DTOs de modelo de checklist (ChecklistTemplateDto, ChecklistTemplateBody) e o mapeamento
// (ExecucaoMapas.Template) são do módulo `execucao`, que os criou JÁ PARA ESTA TELA e de propósito
// não mapeou rotas de CRUD — elas são estas. Reaproveitados em vez de duplicados.

/// <summary>Resposta de <c>POST /api/configuracoes/checklists/restaurar-padrao</c>.</summary>
public sealed record RestaurarChecklistsResponse(int ItensCriados, IReadOnlyList<Execucao.ChecklistTemplateDto> Modelos);
