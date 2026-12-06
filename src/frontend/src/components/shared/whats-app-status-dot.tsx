// Ponto de cor do estado da sessão do WhatsApp (TELAS §4; módulo `integracoes` é o dono).
// Usado no card de Integrações, no banner do Radar e onde mais precisar mostrar "o WhatsApp está no ar?".
// Nunca depende só de cor: o rótulo em texto acompanha (e há `title`/`aria-label` quando o rótulo é escondido).
import { WHATSAPP_ESTADO_AJUDA, WHATSAPP_ESTADO_COLORS, whatsAppEstadoLabel } from "@/lib/labels/integracoes";
import type { WhatsAppEstado } from "@/lib/api/integracoes";
import { cx } from "@/utils/cx";

const PONTO: Record<"success" | "warning" | "error" | "gray", string> = {
    success: "bg-success-solid",
    warning: "bg-warning-solid",
    error: "bg-error-solid",
    gray: "bg-fg-quaternary",
};

export interface WhatsAppStatusDotProps {
    estado: WhatsAppEstado | string | null | undefined;
    /** false esconde o texto (fica só o ponto, com o rótulo no `title`). */
    showLabel?: boolean;
    /** Acrescenta a linha de ajuda do estado abaixo do rótulo. */
    showHint?: boolean;
    size?: "sm" | "md";
    className?: string;
}

export function WhatsAppStatusDot({ estado, showLabel = true, showHint = false, size = "md", className }: WhatsAppStatusDotProps) {
    const chave = ((estado ?? "unknown") as WhatsAppEstado) in WHATSAPP_ESTADO_COLORS ? (estado as WhatsAppEstado) : "unknown";
    const cor = WHATSAPP_ESTADO_COLORS[chave];
    const rotulo = whatsAppEstadoLabel(chave);
    const conectando = chave === "connecting";

    return (
        <span className={cx("inline-flex items-start gap-2", className)}>
            <span
                aria-hidden="true"
                className={cx(
                    "mt-1.5 shrink-0 rounded-full",
                    size === "sm" ? "size-2" : "size-2.5",
                    PONTO[cor],
                    // Pulsa só enquanto está pareando; respeita quem pediu menos movimento.
                    conectando && "motion-safe:animate-pulse",
                )}
            />
            {showLabel ? (
                <span className="flex flex-col gap-0.5">
                    <span className={cx("font-medium text-primary", size === "sm" ? "text-xs" : "text-sm")}>{rotulo}</span>
                    {showHint && <span className="text-xs text-tertiary">{WHATSAPP_ESTADO_AJUDA[chave]}</span>}
                </span>
            ) : (
                <span className="sr-only">{rotulo}</span>
            )}
        </span>
    );
}

export default WhatsAppStatusDot;
