// Rótulos pt-BR do módulo catálogo (DOMINIO §7) — espelho de `MareAuto.API.Common.Rotulos.Catalogo`.
// O integrador re-exporta em src/lib/labels.ts.
import type { CatalogKind, ReajusteAlvo } from "@/lib/api/catalogo";
import type { PriceType } from "@/lib/api/types";

export const PRICE_TYPE_LABELS: Record<PriceType, string> = {
    Fixed: "Preço fixo",
    Hourly: "Por hora",
};

/** Explicação curta do tipo de preço, para o rádio do formulário. */
export const PRICE_TYPE_HINTS: Record<PriceType, string> = {
    Fixed: "Valor cobrado sempre igual, independente do tempo.",
    Hourly: "Valor-hora × tempo padrão. Em branco usa o valor-hora da oficina.",
};

export const CATALOG_KIND_LABELS: Record<CatalogKind, string> = {
    servico: "Serviço",
    peca: "Peça",
    kit: "Kit",
};

export const CATALOG_KIND_PLURAL_LABELS: Record<CatalogKind, string> = {
    servico: "Serviços",
    peca: "Peças",
    kit: "Kits",
};

/** Cor do badge por tipo (tokens do Badge da Untitled UI). */
export const CATALOG_KIND_COLORS: Record<CatalogKind, "brand" | "blue" | "purple"> = {
    servico: "brand",
    peca: "blue",
    kit: "purple",
};

export const REAJUSTE_ALVO_LABELS: Record<ReajusteAlvo, string> = {
    servicos: "Serviços",
    pecas: "Peças",
};

/** Unidades de venda da peça (as mesmas de `GET /api/catalogo/opcoes`). */
export const UNIDADE_LABELS: Record<string, string> = {
    UN: "Unidade",
    L: "Litro",
    ML: "Mililitro",
    KG: "Quilo",
    G: "Grama",
    M: "Metro",
    PAR: "Par",
    JG: "Jogo",
    CX: "Caixa",
    KIT: "Kit",
};

export function unidadeLabel(unidade: string | null | undefined): string {
    if (!unidade) return "";
    return UNIDADE_LABELS[unidade.toUpperCase()] ?? unidade;
}

/** Minutos → "1 h 30 min" (o catálogo guarda minutos; a tela fala em horas). */
export function tempoLabel(minutos: number | null | undefined): string {
    if (minutos === null || minutos === undefined || minutos <= 0) return "—";
    const horas = Math.floor(minutos / 60);
    const resto = minutos % 60;
    if (horas === 0) return `${resto} min`;
    if (resto === 0) return `${horas} h`;
    return `${horas} h ${resto} min`;
}

/** Minutos → horas decimais para o input ("90" → 1,5). */
export function minutosParaHoras(minutos: number | null | undefined): number | null {
    if (minutos === null || minutos === undefined) return null;
    return Math.round((minutos / 60) * 100) / 100;
}

export function horasParaMinutos(horas: number | null | undefined): number {
    if (horas === null || horas === undefined) return 0;
    return Math.round(horas * 60);
}

/** Texto curto da garantia do item: "90 dias ou 5.000 km". */
export function garantiaLabel(dias: number | null | undefined, km: number | null | undefined): string {
    const partes: string[] = [];
    if (dias) partes.push(`${dias} ${dias === 1 ? "dia" : "dias"}`);
    if (km) partes.push(`${km.toLocaleString("pt-BR")} km`);
    return partes.length ? partes.join(" ou ") : "Sem garantia";
}
