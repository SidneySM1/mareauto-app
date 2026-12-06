// Rótulos pt-BR do módulo manutenção (DOMINIO §7), espelhando `MareAuto.API.Common.Rotulos.Manutencao`.
// O integrador re-exporta em `src/lib/labels.ts`.
import type { LastSource, MaintenanceCriticality, PlanStatus, RecordSource, ScheduleSource } from "@/lib/api/types";

export const MAINTENANCE_CRITICALITY_LABELS: Record<MaintenanceCriticality, string> = {
    Safety: "Segurança",
    Engine: "Mecânica",
    Comfort: "Conforto",
};

/** Cor do chip de criticidade (tokens do Badge; nunca cor literal). */
export const MAINTENANCE_CRITICALITY_COLORS: Record<MaintenanceCriticality, "error" | "warning" | "gray"> = {
    Safety: "error",
    Engine: "warning",
    Comfort: "gray",
};

export const PLAN_STATUS_LABELS: Record<PlanStatus, string> = {
    Ok: "Em dia",
    DueSoon: "Vence em breve",
    Overdue: "Vencida",
    NoRecord: "Sem registro",
};

/** Cor do chip de status do item do plano. "Sem registro" é cinza-azulado: é falta de dado, não atraso. */
export const PLAN_STATUS_COLORS: Record<PlanStatus, "success" | "warning" | "error" | "gray"> = {
    Ok: "success",
    DueSoon: "warning",
    Overdue: "error",
    NoRecord: "gray",
};

/** Ordem de atenção na tabela e nas listas: o que precisa de ação primeiro. */
export const PLAN_STATUS_ORDER: Record<PlanStatus, number> = {
    Overdue: 0,
    DueSoon: 1,
    NoRecord: 2,
    Ok: 3,
};

export const LAST_SOURCE_LABELS: Record<LastSource, string> = {
    ServiceOrder: "Feito aqui (OS)",
    Declared: "Declarado pelo cliente",
    Unknown: "Desconhecida",
};

export const RECORD_SOURCE_LABELS: Record<RecordSource, string> = {
    ServiceOrder: "Ordem de serviço",
    Declared: "Declarado",
    Imported: "Importado",
    Radar: "Radar",
};

export const SCHEDULE_SOURCE_LABELS: Record<ScheduleSource, string> = {
    Table: "Tabela do fabricante",
    Ai: "Estimado por IA",
};

/** "a cada 10.000 km ou 12 meses" — o jeito que o mecânico fala do intervalo. */
export function intervaloLabel(km: number | null | undefined, meses: number | null | undefined): string {
    const partes: string[] = [];
    if (km && km > 0) partes.push(`${km.toLocaleString("pt-BR")} km`);
    if (meses && meses > 0) partes.push(meses === 12 ? "1 ano" : meses % 12 === 0 ? `${meses / 12} anos` : `${meses} meses`);
    if (partes.length === 0) return "Sem intervalo definido";
    return `a cada ${partes.join(" ou ")}`;
}

/**
 * Frase curta de "quanto falta", a partir do que o backend já calculou (`faltamKm`, `faltamDias`).
 * Negativo = passou. Usa a dimensão mais próxima do vencimento, que é a que manda no status (RN-30).
 */
export function faltaLabel(faltamKm: number | null | undefined, faltamDias: number | null | undefined): string | null {
    const temKm = faltamKm !== null && faltamKm !== undefined;
    const temDias = faltamDias !== null && faltamDias !== undefined;
    if (!temKm && !temDias) return null;

    const porKm = temKm ? (faltamKm! < 0 ? `passou ${Math.abs(faltamKm!).toLocaleString("pt-BR")} km` : `faltam ${faltamKm!.toLocaleString("pt-BR")} km`) : null;
    const porDia = temDias ? (faltamDias! < 0 ? `venceu há ${diasLabel(Math.abs(faltamDias!))}` : `faltam ${diasLabel(faltamDias!)}`) : null;

    if (porKm && porDia) {
        // A dimensão mais urgente primeiro: já vencida ganha; senão a de menor "folga" relativa.
        if (faltamKm! < 0 || faltamDias! < 0) return faltamKm! <= faltamDias! ? porKm : porDia;
        return faltamDias! <= 30 && faltamKm! > 1000 ? porDia : porKm;
    }
    return porKm ?? porDia;
}

function diasLabel(dias: number): string {
    if (dias === 0) return "hoje";
    if (dias === 1) return "1 dia";
    if (dias < 45) return `${dias} dias`;
    const meses = Math.round(dias / 30);
    if (meses < 12) return `${meses} meses`;
    const anos = Math.floor(meses / 12);
    const resto = meses % 12;
    return resto === 0 ? `${anos} ${anos === 1 ? "ano" : "anos"}` : `${anos} ${anos === 1 ? "ano" : "anos"} e ${resto} meses`;
}
