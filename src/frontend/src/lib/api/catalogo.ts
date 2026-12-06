// Catálogo (API.md §6): busca unificada, serviços, peças, kits, fornecedores, reajuste em lote e
// "Restaurar catálogo padrão". Única porta HTTP do módulo — o integrador registra `catalogo: catalogoApi`
// em lib/api/index.ts. Campos de custo de peça só vêm preenchidos para quem tem `catalogo.ver_custo_peca`;
// campos de saldo só com o módulo Estoque ligado (quem decide é o backend).
import { type PageParams, type Paged, request } from "@/lib/api/client";
import type { PriceType } from "@/lib/api/types";

// ── Tipos ───────────────────────────────────────────────────────────────────

/** Tipo da linha na busca unificada. */
export const CATALOG_KINDS = ["servico", "peca", "kit"] as const;
export type CatalogKind = (typeof CATALOG_KINDS)[number];

export interface CatalogoBuscaItem {
    tipo: CatalogKind;
    id: string;
    codigo: string;
    nome: string;
    preco: number;
    /** Tempo padrão em minutos (serviço e kit). */
    minutos: number | null;
    /** Saldo disponível da peça; null sem o módulo Estoque. */
    saldo: number | null;
    /** Custo da peça; null sem `catalogo.ver_custo_peca`. */
    custo: number | null;
    unidade: string | null;
    garantiaDias: number | null;
    garantiaKm: number | null;
    maintenanceTypeId: string | null;
    ativo: boolean;
}

export interface Servico {
    id: string;
    codigo: string;
    nome: string;
    sinonimos: string[];
    descricao: string | null;
    categoria: string;
    minutosPadrao: number;
    tipoPreco: PriceType;
    tipoPrecoRotulo: string;
    /** Preço cobrado (já calculado quando o tipo é por hora). */
    preco: number;
    /** Valor-hora do item; null = usa o da oficina. */
    valorHora: number | null;
    /** Valor-hora que vale de fato (item ou oficina). */
    valorHoraEfetivo: number;
    garantiaDias: number | null;
    garantiaKm: number | null;
    maintenanceTypeId: string | null;
    comissaoPercent: number | null;
    usoCount: number;
    ativo: boolean;
    ordem: number;
}

export interface ServicoInput {
    codigo: string;
    nome: string;
    sinonimos?: string[];
    descricao?: string | null;
    categoria?: string | null;
    minutosPadrao?: number | null;
    tipoPreco?: PriceType;
    preco?: number | null;
    valorHora?: number | null;
    garantiaDias?: number | null;
    garantiaKm?: number | null;
    maintenanceTypeId?: string | null;
    comissaoPercent?: number | null;
    ativo?: boolean;
    ordem?: number | null;
}

export interface Peca {
    id: string;
    sku: string;
    nome: string;
    sinonimos: string[];
    descricao: string | null;
    fabricante: string | null;
    codigoFabricante: string | null;
    codigoBarras: string | null;
    unidade: string;
    custo: number | null;
    precoVenda: number;
    markupPercent: number | null;
    aplicacao: string | null;
    garantiaDias: number | null;
    saldo: number | null;
    reservado: number | null;
    saldoDisponivel: number | null;
    custoMedio: number | null;
    estoqueMinimo: number | null;
    localizacao: string | null;
    fornecedorId: string | null;
    fornecedorNome: string | null;
    usoCount: number;
    ativo: boolean;
    /** `xmin` (API §0): reenviado no PUT; divergência → 409 conflito_edicao. */
    rowVersion: number | null;
}

export interface PecaInput {
    sku: string;
    nome: string;
    sinonimos?: string[];
    descricao?: string | null;
    fabricante?: string | null;
    codigoFabricante?: string | null;
    codigoBarras?: string | null;
    unidade?: string | null;
    custo?: number | null;
    precoVenda?: number | null;
    markupPercent?: number | null;
    aplicacao?: string | null;
    garantiaDias?: number | null;
    estoqueMinimo?: number | null;
    localizacao?: string | null;
    fornecedorId?: string | null;
    ativo?: boolean;
    rowVersion?: number | null;
}

export interface KitItem {
    kitItemId: string | null;
    tipo: CatalogKind;
    servicoId: string | null;
    pecaId: string | null;
    codigo: string;
    nome: string;
    quantidade: number;
    precoUnitario: number;
    total: number;
    minutos: number | null;
    unidade: string | null;
    garantiaDias: number | null;
    garantiaKm: number | null;
    maintenanceTypeId: string | null;
    ativo: boolean;
}

export interface Kit {
    id: string;
    codigo: string;
    nome: string;
    descricao: string | null;
    ativo: boolean;
    ordem: number;
    itens: KitItem[];
    total: number;
    minutosTotais: number;
}

export interface KitItemInput {
    servicoId?: string | null;
    pecaId?: string | null;
    quantidade: number;
}

export interface KitInput {
    codigo: string;
    nome: string;
    descricao?: string | null;
    ativo?: boolean;
    ordem?: number | null;
    itens: KitItemInput[];
}

export interface Fornecedor {
    id: string;
    nome: string;
    documento: string | null;
    documentoFormatado: string | null;
    telefone: string | null;
    telefoneFormatado: string | null;
    email: string | null;
    contato: string | null;
    prazoEntregaDias: number | null;
    observacoes: string | null;
    ativo: boolean;
    /** Peças que apontam para ele (a tela avisa antes de desativar). */
    pecasVinculadas: number;
}

export interface FornecedorInput {
    nome: string;
    documento?: string | null;
    telefone?: string | null;
    email?: string | null;
    contato?: string | null;
    prazoEntregaDias?: number | null;
    observacoes?: string | null;
    ativo?: boolean;
}

export type ReajusteAlvo = "servicos" | "pecas";

export interface ReajusteItem {
    tipo: CatalogKind;
    id: string;
    codigo: string;
    nome: string;
    categoria: string | null;
    precoAntes: number;
    precoDepois: number;
}

export interface ReajusteResultado {
    alvo: ReajusteAlvo;
    percentual: number;
    previa: boolean;
    total: number;
    somaAntes: number;
    somaDepois: number;
    itens: ReajusteItem[];
}

export interface ReajusteInput {
    alvo: ReajusteAlvo;
    percentual: number;
    categoria?: string | null;
    /** true (padrão) só calcula; false aplica. */
    previa: boolean;
    apenasAtivos?: boolean;
}

export interface RestaurarPadraoResultado {
    servicosCriados: number;
    kitsCriados: number;
    fornecedoresCriados: number;
    vinculosDeManutencao: number;
}

export interface CatalogoOpcoes {
    categorias: string[];
    unidades: string[];
    fabricantes: string[];
    valorHoraPadrao: number;
    estoqueLigado: boolean;
    podeVerCusto: boolean;
    podeEditarServicos: boolean;
    podeEditarPecas: boolean;
    podeReajustar: boolean;
}

export interface CatalogoListaParams extends PageParams {
    ativo?: boolean;
}

export interface ServicosParams extends CatalogoListaParams {
    categoria?: string;
}

export interface PecasParams extends CatalogoListaParams {
    fabricante?: string;
    abaixoDoMinimo?: boolean;
}

export interface BuscaParams {
    q?: string;
    tipos?: CatalogKind[];
    limite?: number;
    incluirInativos?: boolean;
}

// ── Chaves do TanStack Query ────────────────────────────────────────────────
// Sempre ["catalogo", tenantId, ...]: trocar de oficina troca o cache inteiro.

export const catalogoKeys = {
    todos: (tenantId: string | null | undefined) => ["catalogo", tenantId ?? null] as const,
    opcoes: (tenantId: string | null | undefined) => ["catalogo", tenantId ?? null, "opcoes"] as const,
    busca: (tenantId: string | null | undefined, params: BuscaParams) => ["catalogo", tenantId ?? null, "busca", params] as const,
    servicos: (tenantId: string | null | undefined, params: ServicosParams) => ["catalogo", tenantId ?? null, "servicos", params] as const,
    pecas: (tenantId: string | null | undefined, params: PecasParams) => ["catalogo", tenantId ?? null, "pecas", params] as const,
    kits: (tenantId: string | null | undefined, params: CatalogoListaParams) => ["catalogo", tenantId ?? null, "kits", params] as const,
    fornecedores: (tenantId: string | null | undefined, params: CatalogoListaParams) => ["catalogo", tenantId ?? null, "fornecedores", params] as const,
    fornecedoresTodos: (tenantId: string | null | undefined) => ["catalogo", tenantId ?? null, "fornecedores"] as const,
};

// ── API ─────────────────────────────────────────────────────────────────────

export const catalogoApi = {
    opcoes: () => request<CatalogoOpcoes>("/catalogo/opcoes"),

    /** Busca unificada do orçamento (serviços + peças + kits), sem acento e ordenada por uso. */
    busca: ({ q, tipos, limite, incluirInativos }: BuscaParams, signal?: AbortSignal) =>
        request<CatalogoBuscaItem[]>("/catalogo/busca", {
            query: {
                q,
                tipos: tipos?.length ? tipos.join(",") : undefined,
                limite,
                incluirInativos: incluirInativos ? "true" : undefined,
            },
            signal,
        }),

    servicos: {
        listar: (params: ServicosParams = {}) =>
            request<Paged<Servico>>("/catalogo/servicos", { query: { ...params, ativo: boolQuery(params.ativo) } }),
        obter: (id: string) => request<Servico>(`/catalogo/servicos/${id}`),
        criar: (body: ServicoInput) => request<Servico>("/catalogo/servicos", { method: "POST", body }),
        atualizar: (id: string, body: ServicoInput) => request<Servico>(`/catalogo/servicos/${id}`, { method: "PUT", body }),
        ativo: (id: string, ativo: boolean) => request<Servico>(`/catalogo/servicos/${id}/ativo`, { method: "PATCH", body: { ativo } }),
    },

    pecas: {
        listar: (params: PecasParams = {}) =>
            request<Paged<Peca>>("/catalogo/pecas", {
                query: { ...params, ativo: boolQuery(params.ativo), abaixoDoMinimo: params.abaixoDoMinimo ? "true" : undefined },
            }),
        obter: (id: string) => request<Peca>(`/catalogo/pecas/${id}`),
        criar: (body: PecaInput) => request<Peca>("/catalogo/pecas", { method: "POST", body }),
        atualizar: (id: string, body: PecaInput) => request<Peca>(`/catalogo/pecas/${id}`, { method: "PUT", body }),
        ativo: (id: string, ativo: boolean) => request<Peca>(`/catalogo/pecas/${id}/ativo`, { method: "PATCH", body: { ativo } }),
    },

    kits: {
        listar: (params: CatalogoListaParams = {}) =>
            request<Paged<Kit>>("/catalogo/kits", { query: { ...params, ativo: boolQuery(params.ativo) } }),
        /** Kit já EXPANDIDO em itens — é o que o orçamento insere de uma vez (CAT-03). */
        obter: (id: string) => request<Kit>(`/catalogo/kits/${id}`),
        criar: (body: KitInput) => request<Kit>("/catalogo/kits", { method: "POST", body }),
        atualizar: (id: string, body: KitInput) => request<Kit>(`/catalogo/kits/${id}`, { method: "PUT", body }),
        ativo: (id: string, ativo: boolean) => request<Kit>(`/catalogo/kits/${id}/ativo`, { method: "PATCH", body: { ativo } }),
    },

    fornecedores: {
        listar: (params: CatalogoListaParams = {}) =>
            request<Paged<Fornecedor>>("/catalogo/fornecedores", { query: { ...params, ativo: boolQuery(params.ativo) } }),
        obter: (id: string) => request<Fornecedor>(`/catalogo/fornecedores/${id}`),
        criar: (body: FornecedorInput) => request<Fornecedor>("/catalogo/fornecedores", { method: "POST", body }),
        atualizar: (id: string, body: FornecedorInput) => request<Fornecedor>(`/catalogo/fornecedores/${id}`, { method: "PUT", body }),
        ativo: (id: string, ativo: boolean) => request<Fornecedor>(`/catalogo/fornecedores/${id}/ativo`, { method: "PATCH", body: { ativo } }),
    },

    /** Reajuste em lote: `previa: true` só calcula (antes/depois); `false` aplica (auditado). */
    reajuste: (body: ReajusteInput) => request<ReajusteResultado>("/catalogo/reajuste", { method: "POST", body }),

    /** Acrescenta os serviços e kits padrão que faltam; nunca mexe em preço já ajustado. */
    restaurarPadrao: () => request<RestaurarPadraoResultado>("/catalogo/restaurar-padrao", { method: "POST" }),
};

/** `undefined` some da query; `false` precisa virar a string "false" (e não ser omitido). */
function boolQuery(valor: boolean | undefined): string | undefined {
    return valor === undefined ? undefined : valor ? "true" : "false";
}
