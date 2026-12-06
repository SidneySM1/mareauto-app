// Campo de percentual (TELAS §4): markup da peça, comissão, reajuste em lote e desconto do orçamento.
// Aceita vírgula ou ponto, mostra "%" à direita e devolve número (8,5 → 8.5). `null` = vazio.
import { type ReactNode, useEffect, useRef, useState } from "react";
import { Input as AriaInput, Group as AriaGroup, Label as AriaLabel, TextField as AriaTextField } from "react-aria-components";
import { HintText } from "@/components/base/input/hint-text";
import { cx } from "@/utils/cx";

export interface PercentInputProps {
    label?: string;
    /** Percentual (8.5 = 8,5%); `null` = vazio. */
    value: number | null;
    onChange: (value: number | null) => void;
    placeholder?: string;
    hint?: ReactNode;
    isInvalid?: boolean;
    isRequired?: boolean;
    isDisabled?: boolean;
    hideLabel?: boolean;
    /** Aceita negativo (desconto/reajuste para baixo). */
    allowNegative?: boolean;
    /** Casas decimais aceitas (padrão 2). */
    decimals?: number;
    size?: "sm" | "md";
    className?: string;
    autoFocus?: boolean;
    "aria-label"?: string;
}

/** "8,5" → 8.5 · "" → null · "-" (digitando) → null sem apagar o texto. */
function parsePercent(texto: string): number | null {
    const limpo = texto.replace(",", ".");
    if (limpo === "" || limpo === "-" || limpo === "." || limpo === "-.") return null;
    const n = Number(limpo);
    return Number.isFinite(n) ? n : null;
}

function formatPercentText(valor: number | null): string {
    if (valor === null) return "";
    return String(valor).replace(".", ",");
}

export function PercentInput({
    label,
    value,
    onChange,
    placeholder = "0",
    hint,
    isInvalid,
    isRequired,
    isDisabled,
    hideLabel,
    allowNegative,
    decimals = 2,
    size = "md",
    className,
    autoFocus,
    ...props
}: PercentInputProps) {
    const [text, setText] = useState(() => formatPercentText(value));
    const emitido = useRef<number | null>(value);

    useEffect(() => {
        if (value === emitido.current) return;
        emitido.current = value;
        setText(formatPercentText(value));
    }, [value]);

    const handleChange = (bruto: string) => {
        // Mantém só dígitos, um separador decimal e (quando permitido) o sinal à frente.
        let limpo = bruto.replace(/[^\d,.-]/g, "").replace(/(?!^)-/g, "");
        if (!allowNegative) limpo = limpo.replace(/-/g, "");
        const partes = limpo.replace(/\./g, ",").split(",");
        limpo = partes.length > 1 ? `${partes[0]},${partes.slice(1).join("").slice(0, decimals)}` : partes[0];

        setText(limpo);
        const numero = parsePercent(limpo);
        emitido.current = numero;
        onChange(numero);
    };

    return (
        <AriaTextField
            value={text}
            onChange={handleChange}
            isRequired={isRequired}
            isDisabled={isDisabled}
            isInvalid={isInvalid}
            className={cx("flex w-full flex-col gap-1.5", className)}
        >
            {label &&
                (hideLabel ? (
                    <AriaLabel className="sr-only">{label}</AriaLabel>
                ) : (
                    <AriaLabel className="text-sm font-medium text-secondary">
                        {label}
                        {isRequired && <span className="text-brand-tertiary"> *</span>}
                    </AriaLabel>
                ))}

            <AriaGroup
                className={({ isFocusWithin }) =>
                    cx(
                        "flex items-center gap-1.5 rounded-lg bg-primary px-3 shadow-xs ring-1 ring-primary transition ring-inset",
                        size === "sm" ? "h-10" : "h-11",
                        isFocusWithin && "ring-2 ring-brand",
                        isInvalid && "ring-error_subtle",
                        isDisabled && "cursor-not-allowed bg-disabled_subtle",
                    )
                }
            >
                <AriaInput
                    inputMode={allowNegative ? "text" : "decimal"}
                    autoFocus={autoFocus}
                    aria-label={!label ? props["aria-label"] : undefined}
                    placeholder={placeholder}
                    className="min-w-0 flex-1 bg-transparent text-md text-primary tabular-nums outline-hidden placeholder:text-placeholder disabled:cursor-not-allowed disabled:text-disabled"
                />
                <span aria-hidden="true" className="shrink-0 text-md text-tertiary">
                    %
                </span>
            </AriaGroup>

            {hint && <HintText isInvalid={isInvalid}>{hint}</HintText>}
        </AriaTextField>
    );
}
