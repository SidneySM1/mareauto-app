// Chamadas de /api/integracoes (API.md §16). Só este arquivo fala HTTP pelo módulo.
// IMPORTANTE: o backend nunca devolve o valor de um segredo — só `{configurado, final4}`.
// Ao salvar, deixar o campo de segredo vazio MANTÉM o que está gravado; para apagar é preciso
// mandar `limparSegredos: ["token"]`.
//
// As rotas de placa, FIPE e imagens vivem no mesmo prefixo `/api/integracoes`, mas pertencem ao
// módulo `veiculos` (PLANO §3.4): estão em `lib/api/veiculos.ts`, não aqui.
import { type ApiOptions, request } from "./client";
import type { IntegrationStatus } from "./types";

/** Os 11 cards da tela (INTEGRACOES §0). */
export const INTEGRATION_PROVIDERS = [
    "uazapi",
    "kyllm",
    "plate",
    "fipe",
    "images",
    "pix",
    "storage",
    "email",
    "webhooks",
    "webpush",
    "fiscal",
] as const;

export type IntegrationProvider = (typeof INTEGRATION_PROVIDERS)[number];

/** `true` quando já dá para configurar; `"em_breve"` nos cards informativos. */
export type IntegracaoDisponibilidade = boolean | "em_breve";

export interface IntegracaoResumo {
    provider: IntegrationProvider;
    rotulo: string;
    enabled: boolean;
    status: IntegrationStatus;
    statusDetail: string | null;
    lastCheckedAt: string | null;
    hint: string;
    temSegredo: boolean;
    disponivel: IntegracaoDisponibilidade;
}

export interface SegredoResumo {
    configurado: boolean;
    /** Os 4 últimos caracteres do segredo gravado; o valor completo nunca vem. */
    final4: string | null;
}

export interface TesteResultado {
    ok: boolean;
    detalhe: string | null;
    codigo: string | null;
}

/** `config` e `extras` são abertos porque cada provedor tem campos próprios. */
export type IntegracaoConfig = Record<string, unknown>;
export type IntegracaoExtras = Record<string, unknown>;

export interface IntegracaoDetalhe {
    provider: IntegrationProvider;
    rotulo: string;
    hint: string;
    enabled: boolean;
    config: IntegracaoConfig;
    segredos: Record<string, SegredoResumo>;
    status: IntegrationStatus;
    statusDetail: string | null;
    lastCheckedAt: string | null;
    extras: IntegracaoExtras;
    disponivel: IntegracaoDisponibilidade;
    teste?: TesteResultado | null;
}

export interface SalvarIntegracaoPayload {
    enabled?: boolean;
    /** Campo ausente ou `null` não mexe; `""` limpa. */
    config?: IntegracaoConfig;
    /** Valor vazio NÃO apaga o segredo gravado. */
    segredos?: Record<string, string | null>;
    limparSegredos?: string[];
}

export type WhatsAppEstado = "connected" | "connecting" | "disconnected" | "hibernated" | "unknown";

export interface StatusWhatsApp {
    estado: WhatsAppEstado;
    numero: string | null;
    verificadoEm: string;
    provedor: string;
}

export interface GrupoWhatsApp {
    id: string;
    label: string;
}

export interface TesteEnvioResultado {
    ok: boolean;
    providerMessageId: string | null;
    erro: string | null;
    codigo: string | null;
}

export interface TesteIaResultado {
    ok: boolean;
    modelo: string;
    latenciaMs: number;
    tokens: number;
    resposta: string | null;
    chaveDeTeste: boolean;
    detalhe: string | null;
    codigo: string | null;
}

export type AiUseCaseKey =
    | "Radar"
    | "RadarRegenerate"
    | "Diagnosis"
    | "QuoteSuggest"
    | "MessageDraft"
    | "SurveyClassify"
    | "MaintenanceSchedule"
    | "Test";

export interface UsoIaPorCaso {
    caso: AiUseCaseKey;
    rotulo: string;
    chamadas: number;
    tokens: number;
    erros: number;
    fallbacks: number;
    latenciaMediaMs: number;
}

export interface UsoIa {
    periodo: string;
    de: string;
    ate: string;
    chamadas: number;
    tokens: number;
    erros: number;
    fallbacks: number;
    custoEstimado: number;
    porCaso: UsoIaPorCaso[];
}

export interface PixPrevia {
    copiaECola: string;
    /** SVG pronto para injetar; gerado no backend (nunca uma URL de terceiro). */
    qrSvg: string;
}

export const integracoesApi = {
    listar: (opts?: ApiOptions) => request<IntegracaoResumo[]>("/integracoes", opts),

    obter: (provider: IntegrationProvider, opts?: ApiOptions) => request<IntegracaoDetalhe>(`/integracoes/${provider}`, opts),

    salvar: (provider: IntegrationProvider, body: SalvarIntegracaoPayload) =>
        request<IntegracaoDetalhe>(`/integracoes/${provider}`, { method: "PUT", body }),

    /** Teste genérico de um card (armazenamento, SMTP, webhooks, PIX, FIPE, imagens). */
    testar: (provider: IntegrationProvider) => request<TesteResultado>(`/integracoes/${provider}/testar`, { method: "POST" }),

    // ── WhatsApp (uazapi) ───────────────────────────────────────────────────
    statusWhatsApp: (opts?: ApiOptions) => request<StatusWhatsApp>("/integracoes/uazapi/status", opts),

    testarEnvioWhatsApp: (body: { numero: string; texto?: string }) =>
        request<TesteEnvioResultado>("/integracoes/uazapi/testar", { method: "POST", body }),

    listarGrupos: () => request<GrupoWhatsApp[]>("/integracoes/uazapi/grupos", { method: "POST" }),

    rotacionarWebhook: () => request<{ webhookUrl: string }>("/integracoes/uazapi/webhook/rotacionar", { method: "POST" }),

    // ── IA (KyLLM) ──────────────────────────────────────────────────────────
    testarIa: (body?: { prompt?: string }) => request<TesteIaResultado>("/integracoes/kyllm/testar", { method: "POST", body: body ?? {} }),

    usoIa: (periodo: "1d" | "7d" | "30d" | "90d" = "7d", opts?: ApiOptions) =>
        request<UsoIa>("/integracoes/kyllm/uso", { ...opts, query: { periodo } }),

    // ── PIX ─────────────────────────────────────────────────────────────────
    previaPix: (body?: { valor?: number }) => request<PixPrevia>("/integracoes/pix/previa", { method: "POST", body: body ?? {} }),
};

// ── Chaves do TanStack Query ────────────────────────────────────────────────
// Sempre ["integracoes", tenantId, ...]: trocar de oficina nunca mostra dado da outra.
export const integracoesKeys = {
    todas: (tenantId: string | null | undefined) => ["integracoes", tenantId ?? null] as const,
    lista: (tenantId: string | null | undefined) => ["integracoes", tenantId ?? null, "lista"] as const,
    detalhe: (tenantId: string | null | undefined, provider: IntegrationProvider) =>
        ["integracoes", tenantId ?? null, "detalhe", provider] as const,
    statusWhatsApp: (tenantId: string | null | undefined) => ["integracoes", tenantId ?? null, "uazapi", "status"] as const,
    grupos: (tenantId: string | null | undefined) => ["integracoes", tenantId ?? null, "uazapi", "grupos"] as const,
    usoIa: (tenantId: string | null | undefined, periodo: string) => ["integracoes", tenantId ?? null, "kyllm", "uso", periodo] as const,
    previaPix: (tenantId: string | null | undefined, valor?: number) => ["integracoes", tenantId ?? null, "pix", "previa", valor ?? null] as const,
};
