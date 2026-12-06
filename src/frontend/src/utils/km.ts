// Quilometragem: inteiro na API; na tela com milhar ("146.900 km") e versão curta para cards ("147 mil km").

/** Só dígitos, até 7 (9.999.999 km). */
export const kmDigits = (value: string) =>
    value
        .replace(/\D/g, "")
        .replace(/^0+(?=\d)/, "")
        .slice(0, 7);

/** 146900 → "146.900 km"; null → "—". `unit:false` tira o sufixo. */
export function formatKm(value: number | null | undefined, options?: { unit?: boolean; empty?: string }): string {
    if (value === null || value === undefined || Number.isNaN(value)) return options?.empty ?? "—";
    const text = Math.round(value).toLocaleString("pt-BR");
    return options?.unit === false ? text : `${text} km`;
}

/** 146900 → "147 mil km"; 8500 → "8,5 mil km"; 900 → "900 km". Para headline/cards do Radar. */
export function formatKmShort(value: number | null | undefined): string {
    if (value === null || value === undefined || Number.isNaN(value)) return "—";
    if (value < 1000) return `${Math.round(value)} km`;
    const mil = value / 1000;
    const text = mil >= 10 ? Math.round(mil).toString() : mil.toLocaleString("pt-BR", { minimumFractionDigits: 0, maximumFractionDigits: 1 });
    return `${text} mil km`;
}

/** "146.900" | "146900 km" | "146 900" → 146900. Vazio → null. */
export function parseKm(text: string | null | undefined): number | null {
    if (text === null || text === undefined) return null;
    const digits = text.replace(/\D/g, "");
    if (!digits) return null;
    return Number(digits);
}

/** Máscara enquanto digita: "146900" → "146.900". */
export function maskKm(input: string): string {
    const digits = kmDigits(input);
    if (!digits) return "";
    return Number(digits).toLocaleString("pt-BR");
}

/**
 * Aviso de km menor que o último registrado (VEI-06): não bloqueia, só avisa; a tela pede motivo de correção.
 * Devolve a mensagem ou null quando está tudo certo.
 */
export function kmLowerWarning(novo: number | null | undefined, ultimo: number | null | undefined): string | null {
    if (novo === null || novo === undefined || ultimo === null || ultimo === undefined) return null;
    if (novo >= ultimo) return null;
    return `Km menor que o último registrado (${formatKm(ultimo, { unit: false })}).`;
}
