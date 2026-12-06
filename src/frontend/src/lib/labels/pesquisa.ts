// Rótulos pt-BR do módulo pesquisa, espelhando `MareAuto.API.Common.Rotulos.Pesquisa` e as faixas de
// `NpsCategorias` do backend. O integrador re-exporta em `src/lib/labels.ts`.
import type { NpsCategory } from "@/lib/api/pesquisas";

export const NPS_CATEGORY_LABELS: Record<NpsCategory, string> = {
    Promoter: "Promotor",
    Passive: "Neutro",
    Detractor: "Detrator",
};

/** Cor do chip por faixa (tokens do Badge; nunca cor literal). */
export const NPS_CATEGORY_COLORS: Record<NpsCategory, "success" | "warning" | "error"> = {
    Promoter: "success",
    Passive: "warning",
    Detractor: "error",
};

/** Menor nota que conta como promotora / maior que conta como detratora (mesmas constantes do back). */
export const NOTA_PROMOTOR = 9;
export const NOTA_DETRATOR = 6;

export function npsCategoryDe(nota: number): NpsCategory {
    if (nota >= NOTA_PROMOTOR) return "Promoter";
    if (nota <= NOTA_DETRATOR) return "Detractor";
    return "Passive";
}

export const npsCategoryLabel = (categoria: NpsCategory) => NPS_CATEGORY_LABELS[categoria] ?? categoria;

/** Cor da nota na lista e na página pública: a mesma lógica das três faixas. */
export const notaColor = (nota: number) => NPS_CATEGORY_COLORS[npsCategoryDe(nota)];

/** NPS como a tela mostra: inteiro com sinal, "—" quando não há resposta. */
export function formatNps(nps: number | null | undefined): string {
    if (nps === null || nps === undefined) return "—";
    return nps > 0 ? `+${nps}` : String(nps);
}

/** Média de 0 a 10 com uma casa ("8,4"); "—" sem resposta. */
export function formatMediaNota(media: number | null | undefined): string {
    if (media === null || media === undefined) return "—";
    return media.toLocaleString("pt-BR", { minimumFractionDigits: 1, maximumFractionDigits: 1 });
}

/** Taxa de resposta ("62%"); "—" quando nenhum convite saiu. */
export function formatTaxaDeResposta(taxa: number | null | undefined): string {
    if (taxa === null || taxa === undefined) return "—";
    return `${Math.round(taxa)}%`;
}

/** Data curta no fuso da oficina ("06/12/2026 14:03"). */
export function pesquisaDataFormatada(iso: string | null | undefined, timezone?: string): string {
    if (!iso) return "—";
    const data = new Date(iso);
    if (Number.isNaN(data.getTime())) return "—";
    return data.toLocaleString("pt-BR", {
        day: "2-digit",
        month: "2-digit",
        year: "numeric",
        hour: "2-digit",
        minute: "2-digit",
        timeZone: timezone,
    });
}

/** Períodos em chips da tela de Satisfação (olham para trás, ao contrário do DateChips da fundação). */
export const PERIODOS_PESQUISA = [
    { id: "30", label: "30 dias", dias: 30 },
    { id: "90", label: "90 dias", dias: 90 },
    { id: "365", label: "12 meses", dias: 365 },
    { id: "tudo", label: "Tudo", dias: null },
] as const;

export type PeriodoPesquisa = (typeof PERIODOS_PESQUISA)[number]["id"];

const iso = (data: Date) => data.toISOString().slice(0, 10);

/** Converte o chip de período nas datas `de`/`ate` que a API espera (YYYY-MM-DD). */
export function periodoParaDatas(periodo: PeriodoPesquisa, hoje = new Date()): { de: string | null; ate: string | null } {
    const item = PERIODOS_PESQUISA.find((p) => p.id === periodo);
    if (!item?.dias) return { de: null, ate: null };
    const inicio = new Date(hoje);
    inicio.setDate(inicio.getDate() - item.dias);
    return { de: iso(inicio), ate: iso(hoje) };
}
