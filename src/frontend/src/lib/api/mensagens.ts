// Chamadas HTTP do módulo `mensagens` (API §15). Só este arquivo fala com /api/mensagens,
// /api/notificacoes e /api/mensagens/fila. O INTEGRADOR registra `mensagensApi` em src/lib/api/index.ts.
import type {
    Audience,
    NotificationChannel,
    NotificationSeverity,
    OutboxChannel,
    OutboxStatus,
    TemplateChannel,
    UserRole,
    WindowKind,
} from "@/lib/api/types";
import { request } from "./client";

// ── §15.1 Regras e modelos ─────────────────────────────────────────────────

export interface RegraMensagem {
    enabled: boolean;
    canais: NotificationChannel[];
    papeis: UserRole[];
    papeisFallback: UserRole[];
    grupoJid: string | null;
    janela: WindowKind;
    janelaRotulo: string;
    /** `null` = 1× por item (janela infinita); `0` = sem dedupe. */
    dedupeMin: number | null;
    coalesceMin: number;
    marketing: boolean;
    severidade: NotificationSeverity;
    severidadeRotulo: string;
    /** Ainda igual ao padrão do sistema (nunca editada pela oficina). */
    padrao: boolean;
}

export interface ModeloMensagem {
    id: string;
    canal: TemplateChannel;
    canalRotulo: string;
    audiencia: Audience;
    audienciaRotulo: string;
    assunto: string | null;
    corpo: string;
    padrao: boolean;
    avisos: string[];
}

export interface EventoMensagem {
    eventKey: string;
    rotulo: string;
    grupo: string;
    descricao: string;
    variaveis: string[];
    regra: RegraMensagem;
    templates: ModeloMensagem[];
}

export interface SalvarRegraPayload {
    enabled?: boolean;
    canais?: NotificationChannel[];
    papeis?: UserRole[];
    papeisFallback?: UserRole[];
    grupoJid?: string | null;
    janela?: WindowKind;
    dedupeMin?: number | null;
    /** `true` manda o dedupe para "1× por item" (null no backend). */
    dedupeUmaVezPorEntidade?: boolean;
    coalesceMin?: number;
    marketing?: boolean;
    severidade?: NotificationSeverity;
}

export interface PreviaResultado {
    renderizado: string;
    avisos: string[];
    truncado: boolean;
}

export interface VariavelMensagem {
    nome: string;
    grupo: string;
    descricao: string;
    exemplo: string;
    soEmBloco: boolean;
}

// ── §15.2 Fila ─────────────────────────────────────────────────────────────

export interface FilaEntidade {
    tipo: string;
    id: string;
    rotulo: string;
}

export interface FilaItem {
    id: string;
    criadaEm: string;
    agendadaPara: string;
    /** Já mascarado pelo backend para quem não tem `clientes.telefone_completo`. */
    destino: string;
    eventKey: string;
    eventRotulo: string;
    canal: OutboxChannel;
    canalRotulo: string;
    status: OutboxStatus;
    statusRotulo: string;
    motivoSupressao: string | null;
    tentativas: number;
    ultimoErro: string | null;
    enviadaEm: string | null;
    providerMessageId: string | null;
    marketing: boolean;
    entidade: FilaEntidade | null;
}

export interface FilaContadores {
    pendentes: number;
    aguardandoJanela: number;
    falhas24h: number;
    suprimidas24h: number;
}

export interface FilaResposta {
    items: FilaItem[];
    total: number;
    page: number;
    pageSize: number;
    contadores: FilaContadores;
}

export interface FilaDetalhe {
    resumo: FilaItem;
    corpo: string;
    midiaUrl: string | null;
    erroBruto: string | null;
    clienteId: string | null;
}

export interface FilaFiltros {
    status?: OutboxStatus | "";
    canal?: OutboxChannel | "";
    clienteId?: string;
    entidadeTipo?: string;
    entidadeId?: string;
    eventKey?: string;
    de?: string;
    ate?: string;
    q?: string;
    page?: number;
    pageSize?: number;
}

export interface EnvioResultado {
    id: string;
    status: OutboxStatus;
    agendadaPara: string;
    destino: string;
}

export interface AvulsaPayload {
    clienteId?: string;
    telefone?: string;
    texto: string;
    osId?: string;
    midiaUrl?: string;
    midiaTipo?: string;
    midiaNome?: string;
}

export interface RedigirPayload {
    objetivo: string;
    osId?: string;
    contexto?: string;
    clienteNome?: string;
}

export interface RedigirResultado {
    mensagem: string;
    tom: string;
    /** `true` = veio do modelo (sem IA configurada ou IA indisponível). */
    fallback: boolean;
}

// ── §15.3 Sino ─────────────────────────────────────────────────────────────

export interface Notificacao {
    id: string;
    eventKey: string;
    titulo: string;
    corpo: string;
    severidade: NotificationSeverity;
    link: string;
    entidadeTipo: string | null;
    entidadeId: string | null;
    criadaEm: string;
    lidaEm: string | null;
}

export interface TipoDeNotificacao {
    eventKey: string;
    rotulo: string;
    total: number;
}

export interface NotificacoesResposta {
    items: Notificacao[];
    total: number;
    page: number;
    pageSize: number;
    naoLidas: number;
    tipos: TipoDeNotificacao[];
}

export const mensagensApi = {
    // §15.1
    eventos: () => request<EventoMensagem[]>("/mensagens/eventos"),

    salvarRegra: (eventKey: string, payload: SalvarRegraPayload) =>
        request<RegraMensagem>(`/mensagens/eventos/${encodeURIComponent(eventKey)}/regra`, { method: "PUT", body: payload }),

    salvarModelo: (eventKey: string, canal: TemplateChannel, audiencia: Audience, body: { corpo: string; assunto?: string | null }) =>
        request<{ template: ModeloMensagem; avisos: string[] }>(
            `/mensagens/eventos/${encodeURIComponent(eventKey)}/templates/${canal}/${audiencia}`,
            { method: "PUT", body },
        ),

    restaurarModelo: (eventKey: string, canal: TemplateChannel, audiencia: Audience) =>
        request<ModeloMensagem>(
            `/mensagens/eventos/${encodeURIComponent(eventKey)}/templates/${canal}/${audiencia}/restaurar`,
            { method: "POST" },
        ),

    previa: (corpo: string, eventKey?: string) =>
        request<PreviaResultado>("/mensagens/previa", { method: "POST", body: { corpo, eventKey } }),

    enviarTeste: (eventKey: string, canal?: TemplateChannel) =>
        request<EnvioResultado>("/mensagens/teste", { method: "POST", body: { eventKey, canal } }),

    variaveis: () => request<VariavelMensagem[]>("/mensagens/variaveis"),

    // §15.2
    fila: (filtros: FilaFiltros = {}) =>
        request<FilaResposta>("/mensagens/fila", {
            query: {
                status: filtros.status || undefined,
                canal: filtros.canal || undefined,
                clienteId: filtros.clienteId,
                entidadeTipo: filtros.entidadeTipo,
                entidadeId: filtros.entidadeId,
                eventKey: filtros.eventKey,
                de: filtros.de,
                ate: filtros.ate,
                q: filtros.q,
                page: filtros.page,
                pageSize: filtros.pageSize,
            },
        }),

    filaItem: (id: string) => request<FilaDetalhe>(`/mensagens/fila/${id}`),

    reenviar: (id: string) => request<EnvioResultado>(`/mensagens/fila/${id}/reenviar`, { method: "POST" }),

    cancelar: (id: string) => request<EnvioResultado>(`/mensagens/fila/${id}/cancelar`, { method: "POST" }),

    /** `idempotencyKey` evita mensagem dobrada quando o usuário toca duas vezes em "Enviar". */
    avulsa: (payload: AvulsaPayload, idempotencyKey?: string) =>
        request<EnvioResultado>("/mensagens/avulsa", {
            method: "POST",
            body: payload,
            headers: idempotencyKey ? { "Idempotency-Key": idempotencyKey } : undefined,
        }),

    redigir: (payload: RedigirPayload) => request<RedigirResultado>("/mensagens/redigir", { method: "POST", body: payload }),

    // §15.3
    notificacoes: (params: { naoLidas?: boolean; eventKey?: string; page?: number; pageSize?: number } = {}) =>
        request<NotificacoesResposta>("/notificacoes", {
            query: {
                naoLidas: params.naoLidas ? "true" : undefined,
                eventKey: params.eventKey,
                page: params.page,
                pageSize: params.pageSize,
            },
        }),

    contador: () => request<{ naoLidas: number }>("/notificacoes/contador"),

    marcarLida: (id: string) => request<Notificacao>(`/notificacoes/${id}/lida`, { method: "POST" }),

    marcarTodasLidas: () => request<{ marcadas: number; naoLidas: number }>("/notificacoes/lidas", { method: "POST" }),
};

/** Chaves do TanStack Query do módulo (CONTEXTO §5.2: ["mensagens", tenantId, ...]). */
export const mensagensKeys = {
    eventos: (tenantId: string | null) => ["mensagens", tenantId, "eventos"] as const,
    variaveis: (tenantId: string | null) => ["mensagens", tenantId, "variaveis"] as const,
    fila: (tenantId: string | null, filtros: FilaFiltros) => ["mensagens", tenantId, "fila", filtros] as const,
    filaItem: (tenantId: string | null, id: string) => ["mensagens", tenantId, "fila", id] as const,
    notificacoes: (tenantId: string | null, filtros: { naoLidas?: boolean; eventKey?: string; page?: number }) =>
        ["notificacoes", tenantId, filtros] as const,
    contador: (tenantId: string | null) => ["notificacoes", tenantId, "contador"] as const,
};
