// Pesquisa de satisfação / NPS (API.md §19): a tela interna `/pesquisas` e a página pública
// `/p/pesquisa/:token`. Toda chamada HTTP do módulo mora aqui; as páginas só usam `pesquisasApi`.
// O integrador registra em `lib/api/index.ts` como `pesquisas`.
import { request } from "./client";
import type { PageParams, Paged } from "./client";

// ── Tipos de resposta ──────────────────────────────────────────────────────

/** Faixa do NPS da nota (0–6 detrator, 7–8 neutro, 9–10 promotor). */
export type NpsCategory = "Promoter" | "Passive" | "Detractor";

export interface ClienteDaPesquisa {
    id: string;
    nome: string;
    primeiroNome: string;
    /** null para quem não tem `clientes.telefone_completo`. */
    telefone: string | null;
    telefoneMascarado: string | null;
}

export interface MecanicoDaPesquisa {
    id: string;
    nome: string;
}

export interface PesquisaItem {
    id: string;
    osId: string;
    /** 0 enquanto o módulo `os` não estiver integrado (a OS não pôde ser lida). */
    osNumero: number;
    /** null enquanto o cliente não responde. */
    nota: number | null;
    categoria: NpsCategory | null;
    categoriaRotulo: string | null;
    comentario: string | null;
    enviadaEm: string | null;
    respondidaEm: string | null;
    cliente: ClienteDaPesquisa;
    veiculo: string;
    placa: string | null;
    mecanico: MecanicoDaPesquisa | null;
    /** Nota ≤ 6 ainda sem retorno registrado: é o destaque da tela. */
    retornoNecessario: boolean;
    retornoFeito: boolean;
    retornoNotas: string | null;
    retornoFeitoPorId: string | null;
    retornoFeitoPorNome: string | null;
}

export interface ResumoDasPesquisas {
    respostas: number;
    enviadas: number;
    /** % de quem respondeu; null sem convite nenhum. */
    taxaDeResposta: number | null;
    media: number | null;
    /** −100 a 100; null sem resposta (a tela mostra "—", nunca zero). */
    nps: number | null;
    promotores: number;
    neutros: number;
    detratores: number;
    retornosPendentes: number;
}

export interface MecanicoComNps {
    id: string;
    nome: string;
    respostas: number;
    media: number | null;
    nps: number | null;
}

export interface PesquisasResposta extends Paged<PesquisaItem> {
    resumo: ResumoDasPesquisas;
    /** NPS por mecânico do período — também alimenta o filtro de mecânico. */
    mecanicos: MecanicoComNps[];
}

export interface PesquisasFiltro extends PageParams {
    /** Data (YYYY-MM-DD) inclusiva. */
    de?: string | null;
    ate?: string | null;
    mecanicoId?: string | null;
    /** Nota máxima (6 = só as notas baixas). */
    notaMax?: number | null;
}

export interface RetornoRegistrado {
    id: string;
    retornoFeito: boolean;
    retornoNotas: string | null;
    retornoFeitoPorId: string | null;
}

// ── Pública ────────────────────────────────────────────────────────────────

export interface OficinaDaPesquisa {
    nome: string;
    logoUrl: string | null;
    /** E.164 sem "+", para o link do wa.me. */
    telefone: string | null;
}

export interface PesquisaPublica {
    oficina: OficinaDaPesquisa;
    veiculo: string;
    placa: string | null;
    osNumero: number | null;
    respondida: boolean;
    perguntaTexto: string;
    nota: number | null;
    comentario: string | null;
    respondidaEm: string | null;
    /** Avaliação pública (Google) — só para nota ≥ 9 e oficina com o link configurado. */
    linkAvaliacao: string | null;
}

export interface PesquisaRespondida {
    obrigado: string;
    linkAvaliacao: string | null;
    nota: number;
}

// ── Cliente ────────────────────────────────────────────────────────────────

export const pesquisasApi = {
    /** Respostas do período com média, NPS e NPS por mecânico (API §19). */
    listar: (filtro: PesquisasFiltro = {}) =>
        request<PesquisasResposta>("/pesquisas", {
            query: {
                de: filtro.de,
                ate: filtro.ate,
                mecanicoId: filtro.mecanicoId,
                notaMax: filtro.notaMax,
                page: filtro.page,
                pageSize: filtro.pageSize,
            },
        }),

    /** Fecha a tarefa de retorno de uma nota baixa. */
    registrarRetorno: (id: string, dados: { nota?: string | null; feitoPor?: string | null }) =>
        request<RetornoRegistrado>(`/pesquisas/${id}/retorno`, { method: "POST", body: dados }),

    /** Página pública aberta pelo link do WhatsApp — sem sessão (`noRefresh`). */
    publica: {
        obter: (token: string) => request<PesquisaPublica>(`/public/pesquisa/${encodeURIComponent(token)}`, { noRefresh: true }),
        responder: (token: string, resposta: { nota: number; comentario?: string | null }) =>
            request<PesquisaRespondida>(`/public/pesquisa/${encodeURIComponent(token)}`, {
                method: "POST",
                body: resposta,
                noRefresh: true,
            }),
    },
};

/** Chaves do TanStack Query do módulo (CONTEXTO §5.2): sempre ["pesquisas", tenantId, ...]. */
export const pesquisasKeys = {
    lista: (tenantId: string | null | undefined, filtro: PesquisasFiltro) => ["pesquisas", tenantId ?? null, "lista", filtro] as const,
    publica: (token: string) => ["pesquisa-publica", token] as const,
};
