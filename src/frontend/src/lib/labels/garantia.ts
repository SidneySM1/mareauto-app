// Rótulos pt-BR do módulo garantia, espelhando `MareAuto.API.Common.Rotulos.Garantia`.
// O integrador re-exporta em `src/lib/labels.ts`.
//
// Os mesmos textos existem no back (a API já devolve `statusRotulo`, `validadeRotulo` e
// `vencimentoRotulo` prontos). Estão aqui porque a tela também monta situações que não vêm de uma
// linha da API: o chip da aba, o texto do estado vazio e a prévia da nova validade no modal.
import type { WarrantyStatus } from "@/lib/api/types";

export const WARRANTY_STATUS_LABELS: Record<WarrantyStatus, string> = {
    Active: "Vigente",
    Expired: "Vencida",
    Claimed: "Acionada",
    Void: "Anulada",
};

/** Cor do selo por situação (tokens do Badge; nunca cor literal). */
export const WARRANTY_STATUS_COLORS: Record<WarrantyStatus, "success" | "gray" | "warning" | "error"> = {
    Active: "success",
    Expired: "gray",
    Claimed: "warning",
    Void: "error",
};

export const warrantyStatusLabel = (status: WarrantyStatus) => WARRANTY_STATUS_LABELS[status] ?? status;

/** Janela de aviso: 15 dias (NOTIFICACOES §3 `warranty.expiring`). A mesma do back. */
export const DIAS_DE_AVISO_DE_GARANTIA = 15;

/** Abas de `/garantias` (TELAS §3.21), na ordem em que a oficina usa. */
export const ABAS_DE_GARANTIA = [
    { id: "vigentes", label: "Vigentes" },
    { id: "expirando", label: `Expirando (${DIAS_DE_AVISO_DE_GARANTIA} dias)` },
    { id: "acionadas", label: "Acionadas" },
    { id: "expiradas", label: "Expiradas" },
    { id: "anuladas", label: "Anuladas" },
] as const;

export type AbaDeGarantia = (typeof ABAS_DE_GARANTIA)[number]["id"];

/** Situações que cada aba pede à API; "expirando" vai com `expirandoEmDias` além do status. */
export const STATUS_DA_ABA: Record<AbaDeGarantia, WarrantyStatus[]> = {
    vigentes: ["Active"],
    expirando: ["Active"],
    acionadas: ["Claimed"],
    expiradas: ["Expired"],
    anuladas: ["Void"],
};

/** Data sem hora (`YYYY-MM-DD`) como a tela mostra ("06/03/2027"); "—" quando não há. */
export function dataDeGarantia(iso: string | null | undefined): string {
    if (!iso) return "—";
    // Só a parte da data: `new Date("2027-03-06")` é UTC e viraria 05/03 em fuso negativo.
    const [ano, mes, dia] = iso.slice(0, 10).split("-");
    if (!ano || !mes || !dia) return "—";
    return `${dia}/${mes}/${ano}`;
}

/** Km com separador de milhar ("152.010 km"); "—" quando não há limite. */
export function kmDeGarantia(km: number | null | undefined): string {
    if (km === null || km === undefined) return "—";
    return `${km.toLocaleString("pt-BR")} km`;
}

/** "até 06/03/2027 ou 152.010 km" — as duas condições, porque vale a primeira que chegar (RN-27). */
export function validadeDeGarantia(ate: string | null | undefined, ateKm: number | null | undefined): string {
    const data = ate ? `até ${dataDeGarantia(ate)}` : null;
    const km = km_(ateKm);
    if (data && km) return `${data} ou ${km}`;
    if (data) return data;
    if (km) return `até ${km}`;
    return "sem limite";
}

function km_(km: number | null | undefined): string | null {
    return km === null || km === undefined ? null : `${km.toLocaleString("pt-BR")} km`;
}

/** "vence em 9 dias", "vence hoje", "venceu há 3 dias" — o mesmo texto do back. */
export function vencimentoDeGarantia(diasParaVencer: number | null | undefined): string {
    if (diasParaVencer === null || diasParaVencer === undefined) return "sem prazo";
    if (diasParaVencer === 0) return "vence hoje";
    if (diasParaVencer === 1) return "vence amanhã";
    if (diasParaVencer > 1) return `vence em ${diasParaVencer} dias`;
    if (diasParaVencer === -1) return "venceu ontem";
    return `venceu há ${-diasParaVencer} dias`;
}

/** Urgência do vencimento para a cor do texto na lista: ≤ 7 dias é aviso, passado é neutro. */
export function tomDoVencimento(diasParaVencer: number | null | undefined): "default" | "warning" | "muted" {
    if (diasParaVencer === null || diasParaVencer === undefined) return "default";
    if (diasParaVencer < 0) return "muted";
    return diasParaVencer <= 7 ? "warning" : "default";
}

/** Limite de caracteres do motivo da anulação (`VoidReason` string(120) — DOMINIO §2.11). */
export const MAX_MOTIVO_ANULACAO = 120;
