// Auditoria (API.md §21) — módulo só de leitura sobre o ActivityLog que a fundação grava.
// Permissão: `auditoria.ver` (Dono e Gerente, REQUISITOS §3). Nada aqui escreve.
import { type PageParams, type Paged, type QueryValue, request, requestBlob } from "./client";

/** Autor da ação. `id` nulo = "Sistema" (worker) ou "Cliente" (link público). */
export interface AuditoriaAtor {
    id: string | null;
    nome: string;
    /** Iniciais prontas para o avatar ("Ana Souza" → "AS"). */
    iniciais: string;
}

/** Como a tela formata o valor de um campo do diff. */
export type AuditoriaTipoValor = "texto" | "numero" | "dinheiro" | "data" | "booleano" | "json";

/**
 * Uma linha do diff. `era = false` significa que o log só registrou o valor usado (não existe "antes"),
 * então a tela não desenha a seta; `era = true` com `de` nulo é campo que nasceu agora.
 */
export interface AuditoriaAlteracao {
    campo: string;
    /** Rótulo pt-BR resolvido pelo backend (`Rotulos.CampoAuditoria`). */
    rotulo: string;
    de: string | null;
    para: string | null;
    tipo: AuditoriaTipoValor;
    era: boolean;
}

export interface AuditoriaItem {
    id: string;
    /** ISO UTC. */
    at: string;
    /** Tipo cru, como gravado (`ServiceOrder`). */
    entidade: string;
    entidadeId: string;
    entidadeRotulo: string;
    /** Chave crua (`service_order.updated`). */
    acao: string;
    acaoRotulo: string;
    ator: AuditoriaAtor;
    /** Alteração sensível (preço depois da aprovação, exclusão, reabertura, reversão). */
    destaque: boolean;
    /** Frase pronta: "Status: Approved → InProgress · +2". Vazia quando o log não tem diff. */
    resumo: string;
    /** Quantas linhas o diff tem (a tabela mostra "+N" sem abrir o detalhe). */
    alteracoes: number;
}

export interface AuditoriaDetalhe extends Omit<AuditoriaItem, "alteracoes"> {
    ip: string | null;
    alteracoes: AuditoriaAlteracao[];
    /** JSON original, para o caso raro em que o diff não dá conta (objeto aninhado, lista). */
    changesJson: string | null;
}

/** Item de Select (CONTEXTO §5.2: `{ id, label }`) com a contagem do período. */
export interface AuditoriaOpcao {
    id: string;
    label: string;
    total: number;
}

export interface AuditoriaOpcoes {
    atores: AuditoriaOpcao[];
    entidades: AuditoriaOpcao[];
    acoes: AuditoriaOpcao[];
}

/** Filtros de API §21. `de`/`ate` aceitam `YYYY-MM-DD` (dia inteiro no fuso da oficina) ou ISO completo. */
export interface AuditoriaFiltros extends Omit<PageParams, "q"> {
    /** Busca livre (ator, ação, tipo de entidade e o próprio diff). `null` = sem busca. */
    q?: string | null;
    entidade?: string | null;
    entidadeId?: string | null;
    acao?: string | null;
    atorId?: string | null;
    de?: string | null;
    ate?: string | null;
    destaque?: boolean | null;
}

/** Só o que a API entende; `null`/`undefined`/"" somem no buildQuery do client. */
function query(filtros: AuditoriaFiltros): Record<string, QueryValue> {
    return {
        page: filtros.page,
        pageSize: filtros.pageSize,
        sort: filtros.sort,
        q: filtros.q,
        entidade: filtros.entidade,
        entidadeId: filtros.entidadeId,
        acao: filtros.acao,
        atorId: filtros.atorId,
        de: filtros.de,
        ate: filtros.ate,
        // false é um filtro válido ("só os sem destaque"), então não pode cair no `||`
        destaque: filtros.destaque ?? undefined,
    };
}

export const auditoriaApi = {
    /** Lista paginada, mais recente primeiro. 403 `sem_permissao` para quem não é Dono/Gerente. */
    listar: (filtros: AuditoriaFiltros = {}) => request<Paged<AuditoriaItem>>("/auditoria", { query: query(filtros) }),

    /** Detalhe com o diff inteiro e o `changesJson`. 404 `nao_encontrado` (inclusive para outra oficina). */
    detalhe: (id: string) => request<AuditoriaDetalhe>(`/auditoria/${id}`),

    /** Opções dos filtros (autores, entidades e ações que realmente existem no período). */
    opcoes: (filtros: Pick<AuditoriaFiltros, "de" | "ate" | "q"> = {}) => request<AuditoriaOpcoes>("/auditoria/filtros", { query: query(filtros) }),

    /** CSV dos mesmos filtros (com BOM e `;`, para abrir no Excel em pt-BR). O nome vem do Content-Disposition. */
    csv: (filtros: AuditoriaFiltros = {}) => requestBlob("/auditoria/csv", query(filtros)),
};
