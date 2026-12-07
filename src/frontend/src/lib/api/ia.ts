// IA (IA.md §4, §5 e §6) — os três usos que acontecem dentro de uma OS:
//   IA-01 diagnóstico preliminar da queixa · IA-02 sugestão de itens de orçamento ·
//   IA-03 redação da mensagem ao cliente.
// Toda chamada HTTP destes usos mora aqui; páginas e componentes só usam `iaApi`.
// O integrador registra em `lib/api/index.ts` como `ia`.
//
// TRÊS COISAS QUE O CONTRATO GARANTE, e que a tela pode assumir sem defender-se:
//   1. nenhuma rota GRAVA nada — o que volta é sugestão para alguém revisar;
//   2. nenhuma rota devolve ERRO quando a IA falha: vem `fallback: true` + `motivo` em português
//      (sem chave, sem crédito, uso desligado no card, provedor fora do ar, resposta fora do
//      formato). Erro só para o que é erro: 403 sem permissão, 404 OS inexistente, 429 no limite;
//   3. `catalogoId` de IA-02 SEMPRE existe no catálogo do tenant (o servidor descarta id inventado)
//      e `precoUnitario` vem do catálogo — a IA nunca define preço.
import { request } from "./client";
import type { ServiceOrderPriority, Urgency } from "./types";

// ── Estado ────────────────────────────────────────────────────────────────

/** `GET /api/ia/estado`: a tela pergunta ANTES de oferecer o botão. */
export interface EstadoDaIa {
    /** Chave gravada, card ligado e fora da janela de indisponibilidade. */
    disponivel: boolean;
    /** Toggle do uso IA-01 no card da integração. */
    diagnostico: boolean;
    /** Toggle do uso IA-02. */
    orcamento: boolean;
    /** Toggle do uso IA-03. */
    mensagens: boolean;
    modelo: string | null;
    /** Por que não está disponível, em português (nulo quando está). */
    motivo: string | null;
}

// ── IA-01 ─────────────────────────────────────────────────────────────────

/** Sistema do carro (lista fechada de IA.md §4). */
export type SistemaDoVeiculo =
    "motor" | "freios" | "suspensao" | "eletrica" | "arrefecimento" | "transmissao" | "direcao" | "ar_condicionado" | "escapamento" | "alimentacao" | "outro";

export type ProbabilidadeDeHipotese = "alta" | "media" | "baixa";

export type UrgenciaDoDiagnostico = "baixa" | "media" | "alta" | "nao_dirigir";

export interface HipoteseDaIa {
    descricao: string;
    probabilidade: ProbabilidadeDeHipotese;
}

export interface DiagnosticoDaIa {
    sintomas: string[];
    sistemasProvaveis: SistemaDoVeiculo[];
    hipoteses: HipoteseDaIa[];
    verificacoesRecomendadas: string[];
    urgencia: UrgenciaDoDiagnostico;
    perguntasAoCliente: string[];
    /** `Urgent` quando a urgência é `nao_dirigir`; SUGERIDA — quem muda a OS é a pessoa. */
    prioridadeSugerida: ServiceOrderPriority | null;
    /** `true` = veio do caminho determinístico, não da IA. */
    fallback: boolean;
    motivo: string | null;
}

export interface DiagnosticoIaInput {
    /** Relato ainda não salvo na OS; vazio usa a queixa gravada. */
    texto?: string | null;
}

// ── IA-02 ─────────────────────────────────────────────────────────────────

export interface ItemSugeridoPelaIa {
    tipo: "servico" | "peca";
    descricao: string;
    /** Id do catálogo do tenant, ou `null` em item livre. */
    catalogoId: string | null;
    codigo: string | null;
    quantidade: number;
    /** Do CATÁLOGO; `null` em item livre — a IA não informa preço (IA.md §5). */
    precoUnitario: number | null;
    minutos: number | null;
    urgencia: Urgency;
    urgenciaRotulo: string;
    justificativa: string | null;
}

export interface SugestaoDeItensDaIa {
    itens: ItemSugeridoPelaIa[];
    observacoes: string | null;
    fallback: boolean;
    motivo: string | null;
}

// ── IA-03 ─────────────────────────────────────────────────────────────────

/** Objetivos de IA.md §6. */
export type ObjetivoDeMensagem =
    "avisar_atraso" | "explicar_orcamento" | "pedir_autorizacao_item" | "cobrar_com_delicadeza" | "agradecer" | "confirmar_agendamento" | "livre";

export interface MensagemIaInput {
    objetivo?: ObjetivoDeMensagem;
    /** Uma linha do que a pessoa quer dizer; usada principalmente no objetivo `livre`. */
    instrucao?: string | null;
}

export interface MensagemDaIa {
    mensagem: string;
    tom: string;
    fallback: boolean;
    motivo: string | null;
    /** Teto que o servidor valida; o contador da prévia sai daqui. */
    limiteDeCaracteres: number;
}

// ── Cliente ───────────────────────────────────────────────────────────────

const base = (osId: string) => `/ia/os/${osId}`;

export const iaApi = {
    /** Estado da integração e dos três toggles. */
    estado: (signal?: AbortSignal) => request<EstadoDaIa>("/ia/estado", { signal }),

    /** IA-01: estrutura a queixa. Nada é salvo — o mecânico revisa e salva pelo módulo `os`. */
    diagnostico: (osId: string, body: DiagnosticoIaInput = {}) => request<DiagnosticoDaIa>(`${base(osId)}/diagnostico`, { method: "POST", body }),

    /** IA-02: sugestões para a pessoa marcar; nada entra no orçamento até ela inserir. */
    itensDeOrcamento: (osId: string) => request<SugestaoDeItensDaIa>(`${base(osId)}/itens-de-orcamento`, { method: "POST" }),

    /** IA-03: texto para a prévia editável. Nada é enviado por esta rota. */
    mensagem: (osId: string, body: MensagemIaInput = {}) => request<MensagemDaIa>(`${base(osId)}/mensagem`, { method: "POST", body }),
};

export const iaKeys = {
    todas: (tenantId: string | null | undefined) => ["ia", tenantId ?? null] as const,
    estado: (tenantId: string | null | undefined) => ["ia", tenantId ?? null, "estado"] as const,
};
