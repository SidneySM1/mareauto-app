// Manutenção preventiva (API.md §11). É a origem dos sinais do Radar: o plano por veículo diz o que
// está vencido, o que vence em breve e o que a oficina nunca registrou. Chaves de cache:
// ["manutencao", tenantId, ...].
import type { LastSource, MaintenanceCriticality, PlanStatus, RecordSource } from "@/lib/api/types";
import { type PageParams, type Paged, request } from "./client";

// ── Tipos de manutenção (Configurações › Manutenção) ───────────────────────

export interface TipoManutencao {
    id: string;
    /** Código estável (ex.: "OilChange") — o Radar e o catálogo referenciam por ele. */
    codigo: string;
    nome: string;
    intervaloKm: number | null;
    intervaloMeses: number | null;
    criticidade: MaintenanceCriticality;
    criticidadeRotulo: string;
    /** Combustíveis a que o item se aplica; null = todos. */
    combustiveis: string[] | null;
    exigeCorreiaDentada: boolean;
    /** Veio do seed de DOMINIO §6 (então "Restaurar padrão" o recria se faltar). */
    padrao: boolean;
    ativo: boolean;
    ordem: number;
}

export interface AtualizarTipoBody {
    nome?: string;
    /** 0 = o item não vence por km. */
    intervaloKm?: number | null;
    /** 0 = o item não vence por tempo. */
    intervaloMeses?: number | null;
    ativo?: boolean;
}

export interface RestaurarPadraoResultado {
    criados: number;
    total: number;
}

// ── Plano do veículo ───────────────────────────────────────────────────────

export interface ItemDoPlano {
    /** Id do MaintenancePlan; vazio ("00000000-…") quando o item ainda não existe no banco. */
    id: string;
    tipoId: string;
    /** Código do tipo (ex.: "TimingBelt"). */
    tipo: string;
    nome: string;
    criticidade: MaintenanceCriticality;
    criticidadeRotulo: string;
    intervaloKm: number | null;
    intervaloMeses: number | null;
    /** true quando a oficina sobrescreveu o intervalo só para este veículo (MAN-02). */
    intervaloSobrescrito: boolean;
    ultimaEm: string | null;
    ultimaKm: number | null;
    ultimaOrigem: LastSource;
    ultimaOrigemRotulo: string;
    proximoKm: number | null;
    proximoEm: string | null;
    status: PlanStatus;
    statusRotulo: string;
    /** Negativo = já passou. */
    faltamKm: number | null;
    faltamDias: number | null;
    adiadoAte: string | null;
    observacao: string | null;
}

export interface PlanoDoVeiculo {
    veiculoId: string;
    /** Km estimado para hoje (RN-06) — é o que decide o status por km. */
    kmProjetado: number;
    mediaDiariaKm: number;
    /** true = sem histórico suficiente, caiu no DefaultDailyKm (40 km/dia). */
    mediaEstimada: boolean;
    kmBase: number;
    kmBaseEm: string | null;
    calculadoEm: string;
    itens: ItemDoPlano[];
}

export interface AjustarPlanoBody {
    intervaloKm?: number | null;
    intervaloMeses?: number | null;
    /** Adia o item até esta data: não escala para "vence em breve"/"vencida" nesse período. */
    adiarAte?: string | null;
    observacao?: string | null;
    /** true limpa o override e volta a herdar os intervalos do tipo. */
    herdarDoTipo?: boolean;
}

// ── Histórico e registros ──────────────────────────────────────────────────

export interface RegistroManutencao {
    id: string;
    tipoId: string;
    tipo: string;
    nome: string;
    realizadoEm: string;
    km: number | null;
    origem: RecordSource;
    origemRotulo: string;
    osId: string | null;
    descricao: string | null;
    realizadoPor: string | null;
    observacao: string | null;
}

export interface NovoRegistroBody {
    /** Um tipo… */
    tipoId?: string;
    /** …ou vários de uma vez (ex.: óleo + filtro na mesma troca). */
    tipoIds?: string[];
    /** Padrão: hoje. Não aceita data futura. */
    data?: string;
    km?: number | null;
    realizadoPor?: string | null;
    observacao?: string | null;
}

export interface RecalculoResultado {
    registrosCriados: number;
    itensRecalculados: number;
    kmProjetado: number;
    itens: ItemDoPlano[];
}

// ── Vencendo (Radar / lembretes) ───────────────────────────────────────────

export interface ManutencaoVencendo {
    planoId: string;
    veiculoId: string;
    placa: string | null;
    marca: string | null;
    familia: string | null;
    anoModelo: number | null;
    kmAtual: number;
    tipoId: string;
    tipo: string;
    nome: string;
    criticidade: MaintenanceCriticality;
    criticidadeRotulo: string;
    proximoKm: number | null;
    proximoEm: string | null;
    status: PlanStatus;
    statusRotulo: string;
    ultimaEm: string | null;
    ultimaKm: number | null;
}

export interface VencendoParams extends PageParams {
    /** Padrão do servidor: "Overdue,DueSoon". */
    status?: string;
    criticidade?: string;
    veiculoId?: string;
}

export const manutencaoApi = {
    /** Tipos da oficina (os 23 semeados de DOMINIO §6 mais o que ela criou). */
    tipos: (ativo?: boolean) => request<TipoManutencao[]>("/manutencao/tipos", { query: { ativo } }),

    /** `manutencao.editar_intervalos`. Intervalo 0 desliga a dimensão (km ou tempo). */
    atualizarTipo: (id: string, body: AtualizarTipoBody) =>
        request<TipoManutencao>(`/manutencao/tipos/${id}`, { method: "PUT", body }),

    /** Recria só os tipos padrão que faltam; não mexe no que a oficina ajustou. */
    restaurarPadrao: () => request<RestaurarPadraoResultado>("/manutencao/tipos/restaurar-padrao", { method: "POST" }),

    /** Plano preventivo do veículo (aba da ficha, TELAS §3.17). */
    plano: (veiculoId: string) => request<PlanoDoVeiculo>(`/manutencao/veiculos/${veiculoId}/plano`),

    /** Override de intervalo ou adiamento deste veículo; devolve o plano já recalculado. */
    ajustarPlano: (veiculoId: string, tipoId: string, body: AjustarPlanoBody) =>
        request<PlanoDoVeiculo>(`/manutencao/veiculos/${veiculoId}/plano/${tipoId}`, { method: "PUT", body }),

    /** Linha do tempo dos registros, do mais recente para o mais antigo. */
    historico: (veiculoId: string, params?: PageParams & { tipoId?: string }) =>
        request<Paged<RegistroManutencao>>(`/manutencao/veiculos/${veiculoId}/historico`, { query: { ...params } }),

    /** "Fiz em outra oficina" (`Source=Declared`) — recalcula o plano e devolve os itens. */
    registrarDeclarado: (veiculoId: string, body: NovoRegistroBody) =>
        request<RecalculoResultado>(`/manutencao/veiculos/${veiculoId}/registros`, { method: "POST", body }),

    /** Força o recálculo do plano (RN-30) na hora. */
    recalcular: (veiculoId: string) =>
        request<RecalculoResultado>(`/manutencao/veiculos/${veiculoId}/recalcular`, { method: "POST" }),

    /** Planos vencidos/vencendo da oficina. */
    vencendo: (params?: VencendoParams) => request<Paged<ManutencaoVencendo>>("/manutencao/vencendo", { query: { ...params } }),
};

/** Chaves de cache do módulo (CONTEXTO §5.2): `["manutencao", tenantId, ...]`. */
export const manutencaoKeys = {
    tipos: (tenantId: string | null | undefined, ativo?: boolean) => ["manutencao", tenantId ?? null, "tipos", ativo ?? null] as const,
    plano: (tenantId: string | null | undefined, veiculoId: string) => ["manutencao", tenantId ?? null, "plano", veiculoId] as const,
    historico: (tenantId: string | null | undefined, veiculoId: string, params?: unknown) =>
        ["manutencao", tenantId ?? null, "historico", veiculoId, params ?? null] as const,
    vencendo: (tenantId: string | null | undefined, params?: unknown) => ["manutencao", tenantId ?? null, "vencendo", params ?? null] as const,
};
