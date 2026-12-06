// Placa brasileira: antiga `AAA-9999` e Mercosul `AAA9A99` (VEI-01). Grava-se normalizada (sem hífen, caixa alta);
// a máscara entra o hífen sozinha ao 4º caractere e rejeita o que não cabe na posição sem apagar o resto.
import type { PlateFormat } from "@/lib/api/types";

const MERCOSUL = /^[A-Z]{3}\d[A-Z]\d{2}$/;
const OLD = /^[A-Z]{3}\d{4}$/;

/** Só letras e dígitos, em caixa alta, até 7 caracteres: "abc-1d23" → "ABC1D23". */
export function normalizePlate(value: string | null | undefined): string {
    return (value ?? "")
        .toUpperCase()
        .replace(/[^A-Z0-9]/g, "")
        .slice(0, 7);
}

/** Formato de uma placa já normalizada; null quando não é válida. */
export function plateFormat(value: string | null | undefined): Extract<PlateFormat, "Mercosul" | "Old"> | null {
    const plate = normalizePlate(value);
    if (MERCOSUL.test(plate)) return "Mercosul";
    if (OLD.test(plate)) return "Old";
    return null;
}

export const isValidPlate = (value: string | null | undefined) => plateFormat(value) !== null;

/** 7 caracteres aceitos pela máscara (pode ainda não ser válida se a pessoa digitou errado). */
export const isPlateComplete = (value: string | null | undefined) => normalizePlate(value).length === 7;

/** "ABC1D23" → "ABC-1D23"; "ABC1234" → "ABC-1234". Entrada inválida/incompleta volta como está (normalizada). */
export function formatPlate(value: string | null | undefined): string {
    const plate = normalizePlate(value);
    if (plate.length <= 3) return plate;
    return `${plate.slice(0, 3)}-${plate.slice(3)}`;
}

/**
 * Máscara enquanto digita: aceita só o que cabe na posição (3 letras, 1 dígito, letra OU dígito, 2 dígitos),
 * caixa alta, hífen automático depois da 3ª letra. Caracteres fora da regra são descartados sem apagar o resto.
 */
export function maskPlate(input: string): string {
    const raw = input.toUpperCase().replace(/[^A-Z0-9]/g, "");
    let out = "";
    for (const ch of raw) {
        const pos = out.length;
        if (pos >= 7) break;
        const isLetter = /[A-Z]/.test(ch);
        const isDigit = /\d/.test(ch);
        if (pos < 3) {
            if (isLetter) out += ch;
        } else if (pos === 3) {
            if (isDigit) out += ch;
        } else if (pos === 4) {
            if (isLetter || isDigit) out += ch;
        } else {
            // Posições 5 e 6: dígitos nos dois formatos
            if (isDigit) out += ch;
        }
    }
    return formatPlate(out);
}

/** Placa parcial para mensagens de grupo (MSG-09): "ABC1D23" → "ABC-1*23". */
export function partialPlate(value: string | null | undefined): string {
    const plate = normalizePlate(value);
    if (plate.length !== 7) return formatPlate(plate);
    return `${plate.slice(0, 3)}-${plate.slice(3, 4)}*${plate.slice(5)}`;
}

/** Texto digitado "parece" uma placa (para a busca global detectar e sugerir "Nova entrada com a placa"). */
export function looksLikePlate(value: string): boolean {
    const plate = normalizePlate(value);
    return plate.length === 7 && isValidPlate(plate);
}
