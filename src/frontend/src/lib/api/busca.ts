// Busca global (API.md §22; BUS-01) — o Ctrl+K do sistema. Uma chamada devolve ordens de serviço,
// veículos e clientes, mais o `tipoDetectado` para a paleta destacar o grupo certo.
// Toda chamada HTTP do módulo mora aqui; o componente só usa `buscaApi`.
// O integrador registra em `lib/api/index.ts` como `busca`.
//
// Os três objetos resumidos (OsResumo, VeiculoResumo, ClienteResumo) são os de `lib/api/types.ts`:
// o backend devolve exatamente os de API §0, então não há tipo novo para a tela aprender.
import { request } from "./client";
import type { ClienteResumo, OsResumo, VeiculoResumo } from "./types";

/** O que o texto digitado parece ser. Decide a ORDEM dos grupos, não o que é consultado. */
export type BuscaTipoDetectado = "placa" | "telefone" | "numero" | "texto";

/** Grupos de resultado da paleta (TELAS §2). `acoes` é o atalho que vai no topo. */
export type BuscaGrupo = "acoes" | "os" | "veiculos" | "clientes";

/**
 * Atalho sugerido. Hoje só `nova_entrada`: placa válida que a oficina ainda não conhece — o caso que
 * mais poupa tempo na recepção (digita a placa do carro que chegou e o wizard abre preenchido).
 * O `tipo` é `string` de propósito: ação nova no backend não quebra a tela, só não é tratada.
 */
export interface BuscaAcao {
    tipo: string;
    /** Normalizada, sem hífen — é o que vai no link `/os/nova?placa=`. */
    placa: string | null;
    /** `ABC-1D23`, como está na chapa do carro. */
    placaFormatada: string | null;
    /** Texto pronto em pt-BR ("Nova entrada com a placa ABC-1D23"). */
    rotulo: string;
}

export interface BuscaVeiculo {
    veiculo: VeiculoResumo;
    /** Dono do veículo; `null` quando o cadastro está órfão. */
    cliente: ClienteResumo | null;
    /** ISO UTC da última OS entregue; `null` para quem nunca passou pela oficina. */
    ultimaVisita: string | null;
}

export interface BuscaCliente {
    cliente: ClienteResumo;
    /** Quantos veículos ativos o cliente tem. */
    veiculos: number;
}

export interface BuscaResultado {
    /** Termo que o backend efetivamente buscou (ecoado para a tela conferir). */
    q: string;
    tipoDetectado: BuscaTipoDetectado;
    acoes: BuscaAcao[];
    os: OsResumo[];
    veiculos: BuscaVeiculo[];
    clientes: BuscaCliente[];
}

/**
 * Chaves do TanStack Query. O 2º item é SEMPRE o tenant: trocar de oficina não pode mostrar o
 * resultado da anterior (mesma convenção de `keepWithin` em `lib/query.ts`).
 */
export const buscaKeys = {
    todas: ["busca"] as const,
    global: (tenantId: string | null | undefined, termo: string) => ["busca", tenantId ?? "sem-tenant", "global", termo] as const,
};

export const buscaApi = {
    /**
     * `GET /api/busca?q=` — mínimo 2 caracteres (menos que isso o backend devolve 400 `validacao`,
     * e a paleta nem chama). Aceita `signal` porque a cada tecla a busca anterior é abortada.
     */
    global: (q: string, signal?: AbortSignal) => request<BuscaResultado>("/busca", { query: { q }, signal }),
};
