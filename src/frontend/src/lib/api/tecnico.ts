// Biblioteca técnica (API.md §26): manual, diagrama elétrico, vista explodida, tabela de torque.
// Toda chamada HTTP do módulo mora aqui; páginas e componentes só usam `tecnicoApi`.
// O integrador registra em `lib/api/index.ts` como `tecnico`.
//
// O MÓDULO NÃO HOSPEDA NADA (APIS-EXTERNAS-VERIFICADAS §8): esse conteúdo é licenciado (Autodata,
// Alldata, Mitchell1, TecDoc, catálogo da montadora) e guardar cópia põe a oficina em risco de
// direito autoral. Por isso não existe aqui nenhuma função de upload, download ou proxy de PDF — só
// `url`. Quem for acrescentar uma, leia a §8 primeiro.
//
// ACRÉSCIMOS a API.md §26, todos em parâmetro ou campo opcional (nenhuma rota nova), relatados ao
// integrador:
//   · `GET /buscas` devolve `sistemas` e `buscadores` junto — a tela não mantém segunda cópia da
//     lista de sistemas, cuja fonte é `BuscasProntas.Sistemas` no servidor;
//   · `GET /links` devolve `tipos`, `sistemas` e `marcas` presentes no acervo (os Selects da tela de
//     gestão sem duas chamadas a mais) e aceita `incluirInativos=true` (a aba "Arquivados");
//   · `tipo` aceita lista separada por vírgula, como o módulo `lembretes` faz;
//   · `PUT` aceita `ativo: true` para devolver ao acervo um link que o `DELETE` tirou;
//   · o `DELETE` responde com o link (que continua existindo, inativo), não `204`.
import { request } from "./client";
import type { VehicleCategory } from "./types";

/** Tipos de link de API.md §26, em snake_case como o contrato os escreve. */
export type TechnicalLinkKind = "manual" | "diagrama" | "vista_explodida" | "torque" | "boletim" | "procedimento_proprio" | "video" | "outro";

/** Buscador da busca pronta. Padrão DuckDuckGo: não pede aceite de cookie no caminho. */
export type Buscador = "DuckDuckGo" | "Google" | "Bing";

export interface OpcaoRotulada {
    id: string;
    rotulo: string;
}

// ── Buscas prontas ─────────────────────────────────────────────────────────

export interface BuscaPronta {
    /** Mesma grafia dos tipos de link, para a tela usar um ícone só. */
    tipo: TechnicalLinkKind;
    /** "Diagrama de freios", "Manual de serviço"… pronto do servidor. */
    rotulo: string;
    /** O que vai ser procurado — a tela mostra para a pessoa conferir antes de tocar. */
    termo: string;
    url: string;
}

export interface VeiculoDaBusca {
    marca: string | null;
    familia: string | null;
    modelo: string | null;
    ano: number | null;
    categoria: VehicleCategory | null;
    categoriaRotulo: string | null;
}

export interface BuscasResposta {
    veiculo: VeiculoDaBusca;
    /** `BuscasProntas.Sistemas` do servidor — a tela não mantém cópia. */
    sistemas: string[];
    /** Vazio quando não se sabe NADA do veículo: botão que leva a busca vazia queima a confiança. */
    buscas: BuscaPronta[];
    buscador: Buscador;
    buscadores: OpcaoRotulada[];
}

// ── Acervo ─────────────────────────────────────────────────────────────────

export interface LinkDoAcervo {
    id: string;
    titulo: string;
    url: string;
    tipo: TechnicalLinkKind;
    tipoRotulo: string;
    marca: string | null;
    familia: string | null;
    anoDe: number | null;
    anoAte: number | null;
    categoria: VehicleCategory | null;
    categoriaRotulo: string | null;
    sistema: string | null;
    observacao: string | null;
    /** "Honda · CG 160 · 2016–2020 · elétrica" ou "Qualquer veículo", pronto do servidor. */
    alcance: string;
    usos: number;
    ultimoUsoEm: string | null;
    ativo: boolean;
    criadoEm: string;
}

export interface AcervoResposta {
    items: LinkDoAcervo[];
    total: number;
    page: number;
    pageSize: number;
    tipos: OpcaoRotulada[];
    /** Sistemas que existem no acervo desta oficina (não a lista inteira de possíveis). */
    sistemas: string[];
    marcas: string[];
}

/** Recorte da consulta. Campo nulo no LINK é que quer dizer "serve para qualquer veículo". */
export interface AcervoFiltro {
    /** Com ele, o servidor resolve marca/família/ano/categoria do cadastro. */
    veiculoId?: string | null;
    marca?: string | null;
    familia?: string | null;
    ano?: number | null;
    categoria?: VehicleCategory | null;
    sistema?: string | null;
    tipo?: TechnicalLinkKind[];
    q?: string | null;
    incluirInativos?: boolean;
    page?: number;
    pageSize?: number;
}

export interface BuscasFiltro {
    veiculoId?: string | null;
    marca?: string | null;
    familia?: string | null;
    modelo?: string | null;
    ano?: number | null;
    categoria?: VehicleCategory | null;
    sistema?: string | null;
    buscador?: Buscador;
}

export interface LinkPayload {
    titulo: string;
    url: string;
    tipo: TechnicalLinkKind;
    marca?: string | null;
    familia?: string | null;
    anoDe?: number | null;
    anoAte?: number | null;
    categoria?: VehicleCategory | null;
    sistema?: string | null;
    observacao?: string | null;
    /** Só no `editar`: devolve ao acervo um link que o `remover` tirou. */
    ativo?: boolean;
}

// ── Cliente ────────────────────────────────────────────────────────────────

export const tecnicoApi = {
    /**
     * Buscas prontas para o veículo da tela. Com `veiculoId` o servidor lê o cadastro; sem ele,
     * aceita marca/família/ano/categoria soltos — é o caso do carro que ainda não existe, que é
     * justamente quando ninguém quer digitar a busca à mão.
     */
    buscas: (filtro: BuscasFiltro = {}) =>
        request<BuscasResposta>("/tecnico/buscas", {
            query: {
                veiculoId: filtro.veiculoId,
                marca: filtro.marca,
                familia: filtro.familia,
                modelo: filtro.modelo,
                ano: filtro.ano,
                categoria: filtro.categoria,
                sistema: filtro.sistema,
                buscador: filtro.buscador,
            },
        }),

    /** Links que servem ao recorte, mais usados primeiro e depois mais recentes. */
    listar: (filtro: AcervoFiltro = {}) =>
        request<AcervoResposta>("/tecnico/links", {
            query: {
                veiculoId: filtro.veiculoId,
                marca: filtro.marca,
                familia: filtro.familia,
                ano: filtro.ano,
                categoria: filtro.categoria,
                sistema: filtro.sistema,
                // Vírgula, nunca a chave repetida: o back faz parse por vírgula e leria só a primeira.
                tipo: filtro.tipo?.length ? filtro.tipo.join(",") : undefined,
                q: filtro.q,
                incluirInativos: filtro.incluirInativos ? "true" : undefined,
                page: filtro.page,
                pageSize: filtro.pageSize,
            },
        }),

    criar: (dados: LinkPayload) => request<LinkDoAcervo>("/tecnico/links", { method: "POST", body: dados }),

    editar: (id: string, dados: LinkPayload) => request<LinkDoAcervo>(`/tecnico/links/${id}`, { method: "PUT", body: dados }),

    /** Inativa (não apaga): o link pode estar citado numa OS antiga. Responde com o link. */
    remover: (id: string) => request<LinkDoAcervo>(`/tecnico/links/${id}`, { method: "DELETE" }),

    /**
     * Conta um uso e marca a data. Exige só `tecnico.ver`: quem usa é o mecânico, que não edita o
     * acervo. É o que faz o link bom subir na lista sem ninguém curar nada.
     */
    usei: (id: string) => request<LinkDoAcervo>(`/tecnico/links/${id}/usei`, { method: "POST" }),
};

/** Chaves do TanStack Query do módulo (CONTEXTO §5.2): sempre ["tecnico", tenantId, ...]. */
export const tecnicoKeys = {
    todas: (tenantId: string | null | undefined) => ["tecnico", tenantId ?? null] as const,
    buscas: (tenantId: string | null | undefined, filtro: BuscasFiltro) => ["tecnico", tenantId ?? null, "buscas", filtro] as const,
    links: (tenantId: string | null | undefined, filtro: AcervoFiltro) => ["tecnico", tenantId ?? null, "links", filtro] as const,
};
