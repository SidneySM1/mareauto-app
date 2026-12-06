// Contrato dos formulários de cada provedor. Todos são controlados pelo slideout: ele guarda o
// rascunho (config + segredos digitados + segredos a limpar) e manda tudo num PUT só.
//
// A separação entre `config` e `segredos` existe porque as regras são diferentes:
// config em branco limpa o campo; segredo em branco MANTÉM o que está gravado.
import type { IntegracaoConfig, IntegracaoDetalhe } from "@/lib/api/integracoes";

export interface IntegrationFormProps {
    /** Resposta do GET: config atual, `segredos.{campo}.final4`, `extras` e status. */
    detalhe: IntegracaoDetalhe;
    /** Rascunho da config (começa igual a `detalhe.config`). */
    config: IntegracaoConfig;
    /** Segredos digitados agora; campo ausente = não mexer. */
    segredos: Record<string, string>;
    /** Campos marcados para apagar. */
    limpar: string[];
    onConfig: (campo: string, valor: unknown) => void;
    onSegredo: (campo: string, valor: string) => void;
    onLimpar: (campo: string, limpar: boolean) => void;
    /** Desabilita tudo enquanto salva. */
    isSaving?: boolean;
}

/** Lê um campo de texto do rascunho, tolerando número/booleano vindos do backend. */
export function texto(config: IntegracaoConfig, campo: string): string {
    const valor = config[campo];
    if (valor === null || valor === undefined) return "";
    return typeof valor === "string" ? valor : String(valor);
}

/** Lê um campo numérico; devolve o padrão quando vazio ou inválido. */
export function numero(config: IntegracaoConfig, campo: string, padrao: number): number {
    const valor = config[campo];
    if (typeof valor === "number" && Number.isFinite(valor)) return valor;
    const convertido = Number(valor);
    return Number.isFinite(convertido) && valor !== "" && valor !== null ? convertido : padrao;
}

export function booleano(config: IntegracaoConfig, campo: string, padrao = false): boolean {
    const valor = config[campo];
    return typeof valor === "boolean" ? valor : padrao;
}

/** `config.usos` do KyLLM: objeto de toggles por caso de uso. */
export function usos(config: IntegracaoConfig): Record<string, boolean> {
    const valor = config.usos;
    if (!valor || typeof valor !== "object" || Array.isArray(valor)) return {};
    return Object.fromEntries(Object.entries(valor as Record<string, unknown>).map(([k, v]) => [k, v === true]));
}

/** Lê uma chave de `extras` como texto (sessão, webhookUrl, aviso…). */
export function extraTexto(detalhe: IntegracaoDetalhe, campo: string): string | null {
    const valor = detalhe.extras?.[campo];
    if (valor === null || valor === undefined) return null;
    return typeof valor === "string" ? valor : String(valor);
}
