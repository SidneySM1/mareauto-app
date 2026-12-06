// CPF e CNPJ (CLI-01): validação por dígito verificador, máscara enquanto digita e formatação para exibir.

export const onlyDigits = (value: string | null | undefined) => (value ?? "").replace(/\D/g, "");

function allSame(digits: string) {
    return /^(\d)\1+$/.test(digits);
}

/** CPF com 11 dígitos e DVs corretos (aceita com ou sem pontuação). */
export function isValidCpf(value: string | null | undefined): boolean {
    const d = onlyDigits(value);
    if (d.length !== 11 || allSame(d)) return false;
    const calc = (len: number) => {
        let sum = 0;
        for (let i = 0; i < len; i++) sum += Number(d[i]) * (len + 1 - i);
        const rest = (sum * 10) % 11;
        return rest === 10 ? 0 : rest;
    };
    return calc(9) === Number(d[9]) && calc(10) === Number(d[10]);
}

/** CNPJ com 14 dígitos e DVs corretos. */
export function isValidCnpj(value: string | null | undefined): boolean {
    const d = onlyDigits(value);
    if (d.length !== 14 || allSame(d)) return false;
    const calc = (len: number) => {
        const weights = len === 12 ? [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2] : [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];
        let sum = 0;
        for (let i = 0; i < len; i++) sum += Number(d[i]) * weights[i];
        const rest = sum % 11;
        return rest < 2 ? 0 : 11 - rest;
    };
    return calc(12) === Number(d[12]) && calc(13) === Number(d[13]);
}

export type DocumentType = "cpf" | "cnpj";

/** Pelo tamanho: 11 dígitos → CPF, 14 → CNPJ, senão null. */
export function documentType(value: string | null | undefined): DocumentType | null {
    const len = onlyDigits(value).length;
    if (len === 11) return "cpf";
    if (len === 14) return "cnpj";
    return null;
}

/** CPF ou CNPJ válido conforme o tamanho. */
export function isValidDocument(value: string | null | undefined): boolean {
    const type = documentType(value);
    if (type === "cpf") return isValidCpf(value);
    if (type === "cnpj") return isValidCnpj(value);
    return false;
}

/** "12345678909" → "123.456.789-09" (parcial enquanto digita). */
export function formatCpf(value: string | null | undefined): string {
    const d = onlyDigits(value).slice(0, 11);
    if (d.length <= 3) return d;
    if (d.length <= 6) return `${d.slice(0, 3)}.${d.slice(3)}`;
    if (d.length <= 9) return `${d.slice(0, 3)}.${d.slice(3, 6)}.${d.slice(6)}`;
    return `${d.slice(0, 3)}.${d.slice(3, 6)}.${d.slice(6, 9)}-${d.slice(9)}`;
}

/** "12345678000199" → "12.345.678/0001-99" (parcial enquanto digita). */
export function formatCnpj(value: string | null | undefined): string {
    const d = onlyDigits(value).slice(0, 14);
    if (d.length <= 2) return d;
    if (d.length <= 5) return `${d.slice(0, 2)}.${d.slice(2)}`;
    if (d.length <= 8) return `${d.slice(0, 2)}.${d.slice(2, 5)}.${d.slice(5)}`;
    if (d.length <= 12) return `${d.slice(0, 2)}.${d.slice(2, 5)}.${d.slice(5, 8)}/${d.slice(8)}`;
    return `${d.slice(0, 2)}.${d.slice(2, 5)}.${d.slice(5, 8)}/${d.slice(8, 12)}-${d.slice(12)}`;
}

/**
 * Máscara única para o campo "CPF/CNPJ": até 11 dígitos formata como CPF; do 12º em diante vira CNPJ.
 * `force` fixa o tipo (ex.: cliente PJ).
 */
export function maskDocument(input: string, force?: DocumentType): string {
    const d = onlyDigits(input).slice(0, 14);
    if (force === "cpf") return formatCpf(d.slice(0, 11));
    if (force === "cnpj") return formatCnpj(d);
    return d.length > 11 ? formatCnpj(d) : formatCpf(d);
}

/** Exibe formatado conforme o tipo; outros tamanhos voltam como vieram. */
export function formatDocument(value: string | null | undefined): string {
    const type = documentType(value);
    if (type === "cpf") return formatCpf(value);
    if (type === "cnpj") return formatCnpj(value);
    return value ?? "";
}

/** Mensagem de erro padrão do campo (ou null quando válido/vazio). */
export function documentError(value: string | null | undefined): string | null {
    const d = onlyDigits(value);
    if (!d) return null;
    const type = documentType(d);
    if (type === "cpf") return isValidCpf(d) ? null : "CPF inválido. Confira os dígitos.";
    if (type === "cnpj") return isValidCnpj(d) ? null : "CNPJ inválido. Confira os dígitos.";
    return "Informe um CPF (11 dígitos) ou CNPJ (14 dígitos).";
}
