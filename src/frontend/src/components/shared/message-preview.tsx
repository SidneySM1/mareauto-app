// Prévia de mensagem WhatsApp em balão (PLANO §3.23: `MessagePreview { value, onChange?, maxLength, footer? }`).
// Com `onChange` o balão é editável (textarea que cresce com o texto) e mostra o contador; sem `onChange` só exibe.
// `footer` é o rodapé fixo não editável (ex.: opt-out anexado pelo sistema). Variáveis `{{a.b}}` ganham destaque.
import { type ReactNode, useId } from "react";
import { HintText } from "@/components/base/input/hint-text";
import { Label } from "@/components/base/input/label";
import { cx } from "@/utils/cx";

export interface MessagePreviewProps {
    value: string;
    onChange?: (value: string) => void;
    /** Limite de caracteres (padrão 1000, MSG-03). */
    maxLength?: number;
    footer?: ReactNode;
    label?: string;
    placeholder?: string;
    hint?: ReactNode;
    isInvalid?: boolean;
    isDisabled?: boolean;
    /** Nome exibido acima do balão (ex.: destinatário). */
    recipient?: string;
    /** Hora exibida no canto do balão (padrão: agora). */
    time?: string;
    autoFocus?: boolean;
    className?: string;
}

const VARIABLE = /(\{\{[^}]+\}\})/g;

function highlightVariables(text: string): ReactNode[] {
    return text.split(VARIABLE).map((part, index) =>
        VARIABLE.test(part) ? (
            <mark key={index} className="rounded bg-brand-primary px-0.5 font-medium text-brand-secondary">
                {part}
            </mark>
        ) : (
            part
        ),
    );
}

export function MessagePreview({
    value,
    onChange,
    maxLength = 1000,
    footer,
    label,
    placeholder = "Escreva a mensagem…",
    hint,
    isInvalid,
    isDisabled,
    recipient,
    time,
    autoFocus,
    className,
}: MessagePreviewProps) {
    const id = useId();
    const length = value.length;
    const over = length > maxLength;
    const near = !over && length > maxLength * 0.9;
    const stamp = time ?? new Date().toLocaleTimeString("pt-BR", { hour: "2-digit", minute: "2-digit" });
    const editable = !!onChange && !isDisabled;

    return (
        <div className={cx("flex flex-col gap-1.5", className)}>
            {label && (
                <Label htmlFor={id} isInvalid={isInvalid || over}>
                    {label}
                </Label>
            )}
            {/* Fundo "conversa" com o balão de quem envia (a oficina) */}
            <div className="rounded-xl bg-secondary p-3">
                {recipient && <p className="mb-2 text-xs text-tertiary">Para {recipient}</p>}
                <div
                    className={cx(
                        "relative ml-auto w-fit max-w-full min-w-[60%] rounded-2xl rounded-tr-sm bg-success-secondary px-3 pt-2 pb-5 text-sm text-primary shadow-xs ring-1 ring-inset",
                        isInvalid || over ? "ring-error_subtle" : "ring-transparent",
                    )}
                >
                    {editable ? (
                        <textarea
                            id={id}
                            value={value}
                            onChange={(event) => onChange?.(event.target.value)}
                            placeholder={placeholder}
                            autoFocus={autoFocus}
                            aria-invalid={isInvalid || over || undefined}
                            aria-describedby={hint ? `${id}-hint` : undefined}
                            rows={3}
                            className="block field-sizing-content w-full resize-none bg-transparent text-sm leading-relaxed text-primary outline-hidden placeholder:text-placeholder"
                        />
                    ) : (
                        <p id={id} className="text-sm leading-relaxed break-words whitespace-pre-wrap">
                            {value ? highlightVariables(value) : <span className="text-placeholder">{placeholder}</span>}
                        </p>
                    )}
                    {footer && <div className="mt-2 border-t border-primary/20 pt-2 text-xs whitespace-pre-wrap text-tertiary">{footer}</div>}
                    <span className="absolute right-3 bottom-1.5 text-[11px] text-tertiary tabular-nums" aria-hidden="true">
                        {stamp}
                    </span>
                </div>
            </div>
            <div className="flex items-start justify-between gap-3">
                {hint ? (
                    <HintText id={`${id}-hint`} isInvalid={isInvalid || over}>
                        {hint}
                    </HintText>
                ) : (
                    <span />
                )}
                {onChange && (
                    <span
                        className={cx(
                            "shrink-0 text-xs tabular-nums",
                            over ? "font-medium text-error-primary" : near ? "text-warning-primary" : "text-tertiary",
                        )}
                        aria-live="polite"
                    >
                        {length}/{maxLength}
                    </span>
                )}
            </div>
        </div>
    );
}
