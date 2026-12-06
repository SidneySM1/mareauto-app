// Campo de dinheiro em pt-BR (TELAS §4): digita por centavos ("128990" → "1.289,90") e devolve número.
// Prefixo "R$" fixo à esquerda; teclado numérico no celular. Usado pelo catálogo, orçamento e financeiro.
import { type ReactNode, useEffect, useRef, useState } from "react";
import { Input as AriaInput, Group as AriaGroup, Label as AriaLabel, TextField as AriaTextField } from "react-aria-components";
import { HintText } from "@/components/base/input/hint-text";
import { cx } from "@/utils/cx";
import { formatMoneyPlain, maskMoney, moneyFromMask } from "@/utils/money";

export interface MoneyInputProps {
    label?: string;
    /** Valor em reais (189.9); `null` = vazio. */
    value: number | null;
    onChange: (value: number | null) => void;
    placeholder?: string;
    hint?: ReactNode;
    isInvalid?: boolean;
    isRequired?: boolean;
    isDisabled?: boolean;
    /** Rótulo só para leitor de tela (campo dentro de tabela/linha). */
    hideLabel?: boolean;
    /** Texto à direita do campo, ex.: "/ hora". */
    suffix?: string;
    size?: "sm" | "md";
    className?: string;
    autoFocus?: boolean;
    "aria-label"?: string;
}

export function MoneyInput({
    label,
    value,
    onChange,
    placeholder = "0,00",
    hint,
    isInvalid,
    isRequired,
    isDisabled,
    hideLabel,
    suffix,
    size = "md",
    className,
    autoFocus,
    ...props
}: MoneyInputProps) {
    // Texto é o estado de digitação; o número só sobe quando dá para interpretar.
    const [text, setText] = useState(() => formatMoneyPlain(value));
    // Último valor que ESTE campo emitiu: serve para distinguir "o pai ecoou o que eu mandei"
    // (não mexe no texto) de "o valor mudou lá fora" (o markup recalculou o preço → reescreve).
    const emitido = useRef<number | null>(value);

    useEffect(() => {
        if (value === emitido.current) return;
        emitido.current = value;
        setText(value === null ? "" : formatMoneyPlain(value));
    }, [value]);

    const handleChange = (bruto: string) => {
        const mascarado = maskMoney(bruto);
        const numero = moneyFromMask(mascarado);
        setText(mascarado);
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
                <span aria-hidden="true" className="shrink-0 text-md text-tertiary">
                    R$
                </span>
                <AriaInput
                    inputMode="decimal"
                    autoFocus={autoFocus}
                    aria-label={!label ? props["aria-label"] : undefined}
                    placeholder={placeholder}
                    className="min-w-0 flex-1 bg-transparent text-md text-primary tabular-nums outline-hidden placeholder:text-placeholder disabled:cursor-not-allowed disabled:text-disabled"
                />
                {suffix && (
                    <span aria-hidden="true" className="shrink-0 text-sm text-tertiary">
                        {suffix}
                    </span>
                )}
            </AriaGroup>

            {hint && <HintText isInvalid={isInvalid}>{hint}</HintText>}
        </AriaTextField>
    );
}
