// Dinheiro em pt-BR: a API manda número decimal (189.9); a tela mostra "R$ 189,90" e o input digita por centavos.

const BRL = new Intl.NumberFormat("pt-BR", { style: "currency", currency: "BRL", minimumFractionDigits: 2, maximumFractionDigits: 2 });
const DECIMAL = new Intl.NumberFormat("pt-BR", { minimumFractionDigits: 2, maximumFractionDigits: 2 });

/** 1289.9 → "R$ 1.289,90". null/undefined/NaN → "—" (ou `empty`). */
export function formatMoney(value: number | null | undefined, options?: { empty?: string; signed?: boolean }): string {
    if (value === null || value === undefined || Number.isNaN(value)) return options?.empty ?? "—";
    const text = BRL.format(Math.abs(value) < 0.005 ? 0 : value).replace(/ /g, " ");
    return options?.signed && value > 0 ? `+${text}` : text;
}

/** 1289.9 → "1.289,90" (sem o símbolo, para inputs). */
export function formatMoneyPlain(value: number | null | undefined): string {
    if (value === null || value === undefined || Number.isNaN(value)) return "";
    return DECIMAL.format(value);
}

/**
 * "R$ 1.289,90" | "1289,90" | "1289.90" | "1.289" → número. Vírgula é decimal; ponto é milhar quando há vírgula,
 * decimal quando é o único separador seguido de 1–2 dígitos. Vazio/inválido → null.
 */
export function parseMoney(text: string | null | undefined): number | null {
    if (text === null || text === undefined) return null;
    let s = text.replace(/[^\d,.\-]/g, "");
    if (!s || s === "-") return null;
    const negative = s.startsWith("-");
    s = s.replace(/-/g, "");
    if (s.includes(",")) {
        s = s.replace(/\./g, "").replace(",", ".");
    } else if ((s.match(/\./g) ?? []).length > 1 || /\.\d{3}$/.test(s)) {
        // "1.289" ou "1.289.000": pontos de milhar
        s = s.replace(/\./g, "");
    }
    const n = Number(s);
    if (!Number.isFinite(n)) return null;
    return negative ? -n : n;
}

/** Máscara por centavos: a pessoa digita "128990" e vê "1.289,90"; "5" → "0,05". Devolve "" sem dígitos. */
export function maskMoney(input: string): string {
    const digits = input.replace(/\D/g, "").replace(/^0+(?=\d)/, "");
    if (!digits) return "";
    const cents = digits.padStart(3, "0");
    const intPart = cents.slice(0, -2);
    const decPart = cents.slice(-2);
    return `${Number(intPart).toLocaleString("pt-BR")},${decPart}`;
}

/** Valor numérico de um texto mascarado por centavos ("1.289,90" → 1289.9; "" → null). */
export function moneyFromMask(masked: string): number | null {
    const digits = masked.replace(/\D/g, "");
    if (!digits) return null;
    return Number(digits) / 100;
}

/** Arredonda a 2 casas sem erro de ponto flutuante (0.1 + 0.2 → 0.3). */
export function roundMoney(value: number): number {
    return Math.round((value + Number.EPSILON) * 100) / 100;
}

/** 8.5 → "8,5%". */
export function formatPercent(value: number | null | undefined, digits = 1): string {
    if (value === null || value === undefined || Number.isNaN(value)) return "—";
    return `${value.toLocaleString("pt-BR", { minimumFractionDigits: 0, maximumFractionDigits: digits })}%`;
}
