// Telefone brasileiro: máscara "(85) 99999-0000" enquanto digita, validação com DDD e conversão para o
// formato da API (E.164 sem "+": "5585999990000"), que é como o backend grava e manda para a uazapi.

/** Mantém só os dígitos, até 11 (DDD + 9 dígitos). Um "55" inicial de 12/13 dígitos é removido. */
export function phoneDigits(value: string | null | undefined) {
    let d = (value ?? "").replace(/\D/g, "");
    if ((d.length === 12 || d.length === 13) && d.startsWith("55")) d = d.slice(2);
    return d.slice(0, 11);
}

/**
 * Máscara de telefone brasileiro enquanto a pessoa digita:
 * "85998124410" → "(85) 99812-4410"; fixo com 10 dígitos → "(85) 3212-4410".
 */
export function formatPhone(value: string | null | undefined) {
    const d = phoneDigits(value);
    if (d.length === 0) return "";
    if (d.length <= 2) return `(${d}`;
    if (d.length <= 6) return `(${d.slice(0, 2)}) ${d.slice(2)}`;
    if (d.length <= 10) return `(${d.slice(0, 2)}) ${d.slice(2, 6)}-${d.slice(6)}`;
    return `(${d.slice(0, 2)}) ${d.slice(2, 7)}-${d.slice(7)}`;
}

/** Mesma máscara, nome explícito para os inputs. */
export const maskPhone = formatPhone;

/** DDDs válidos no Brasil (11–99, sem os inexistentes). */
const VALID_DDD = new Set([
    11, 12, 13, 14, 15, 16, 17, 18, 19, 21, 22, 24, 27, 28, 31, 32, 33, 34, 35, 37, 38, 41, 42, 43, 44, 45, 46, 47, 48, 49, 51, 53, 54, 55, 61, 62, 63, 64, 65,
    66, 67, 68, 69, 71, 73, 74, 75, 77, 79, 81, 82, 83, 84, 85, 86, 87, 88, 89, 91, 92, 93, 94, 95, 96, 97, 98, 99,
]);

/** Celular (11 dígitos, 9 na frente) ou fixo (10 dígitos, 2–5 na frente), sempre com DDD válido. */
export function isValidPhone(value: string | null | undefined) {
    const d = phoneDigits(value);
    if (d.length !== 10 && d.length !== 11) return false;
    if (!VALID_DDD.has(Number(d.slice(0, 2)))) return false;
    const first = d[2];
    if (d.length === 11) return first === "9";
    return first >= "2" && first <= "5";
}

/** Celular (recebe WhatsApp): 11 dígitos começando com 9 após o DDD. */
export const isMobilePhone = (value: string | null | undefined) => isValidPhone(value) && phoneDigits(value).length === 11;

/** "(85) 99999-0000" → "5585999990000" (E.164 sem "+", formato da API/uazapi). Inválido → null. */
export function toE164(value: string | null | undefined): string | null {
    if (!isValidPhone(value)) return null;
    return `55${phoneDigits(value)}`;
}

/** "5585999990000" → "(85) 99999-0000". Aceita também já sem o 55. */
export function fromE164(value: string | null | undefined): string {
    return formatPhone(value);
}

/** Link wa.me para "Falar com a oficina"/"WhatsApp": aceita mascarado ou E.164. */
export function whatsAppLink(value: string | null | undefined, text?: string): string | null {
    const e164 = toE164(value);
    if (!e164) return null;
    return `https://wa.me/${e164}${text ? `?text=${encodeURIComponent(text)}` : ""}`;
}

/** Link tel: para "Ligar". */
export function telLink(value: string | null | undefined): string | null {
    const e164 = toE164(value);
    return e164 ? `tel:+${e164}` : null;
}

/** Mascarado para quem não tem `clientes.telefone_completo`: "(85) 9****-0000". */
export function maskPhoneHidden(value: string | null | undefined): string {
    const d = phoneDigits(value);
    if (d.length < 10) return d ? "(**) *****-****" : "";
    const ddd = d.slice(0, 2);
    const last4 = d.slice(-4);
    const middleLen = d.length - 6;
    return `(${ddd}) ${d[2]}${"*".repeat(middleLen - 1)}-${last4}`;
}
