// Contador de quantidade (TELAS §4): − [ 2 ] + com alvos de 44 px, para o kit e o item do orçamento.
// Aceita fração (4 litros de óleo, 0,5 h) e respeita mínimo, máximo e passo.
import { useEffect, useRef, useState } from "react";
import { Minus, Plus } from "@untitledui/icons";
import { Input as AriaInput, Label as AriaLabel, TextField as AriaTextField } from "react-aria-components";
import { cx } from "@/utils/cx";

export interface QuantityStepperProps {
    value: number;
    onChange: (value: number) => void;
    label?: string;
    min?: number;
    max?: number;
    step?: number;
    /** Casas decimais (0 = só inteiro, padrão 3 como no banco). */
    decimals?: number;
    /** Unidade mostrada depois do número ("L", "UN"). */
    unit?: string | null;
    isDisabled?: boolean;
    size?: "sm" | "md";
    className?: string;
    "aria-label"?: string;
}

function arredondar(valor: number, decimals: number) {
    const fator = 10 ** decimals;
    return Math.round(valor * fator) / fator;
}

function texto(valor: number) {
    return String(valor).replace(".", ",");
}

export function QuantityStepper({
    value,
    onChange,
    label,
    min = 0.001,
    max = 9999,
    step = 1,
    decimals = 3,
    unit,
    isDisabled,
    size = "md",
    className,
    ...props
}: QuantityStepperProps) {
    const [draft, setDraft] = useState(() => texto(value));
    const emitido = useRef(value);

    useEffect(() => {
        if (value === emitido.current) return;
        emitido.current = value;
        setDraft(texto(value));
    }, [value]);

    const emitir = (novo: number) => {
        const limitado = arredondar(Math.min(max, Math.max(min, novo)), decimals);
        emitido.current = limitado;
        setDraft(texto(limitado));
        onChange(limitado);
    };

    const digitar = (bruto: string) => {
        const limpo = bruto.replace(/[^\d,.]/g, "").replace(/\./g, ",");
        setDraft(limpo);
        const n = Number(limpo.replace(",", "."));
        if (limpo !== "" && Number.isFinite(n)) {
            emitido.current = n;
            onChange(arredondar(n, decimals));
        }
    };

    const botao = cx(
        "flex shrink-0 items-center justify-center text-fg-quaternary outline-focus-ring transition",
        "hover:bg-primary_hover hover:text-fg-quaternary_hover focus-visible:outline-2 focus-visible:-outline-offset-2",
        "disabled:cursor-not-allowed disabled:text-fg-disabled",
        size === "sm" ? "size-10" : "size-11",
    );

    return (
        <AriaTextField
            value={draft}
            onChange={digitar}
            onBlur={() => emitir(Number(draft.replace(",", ".")) || min)}
            isDisabled={isDisabled}
            className={cx("flex flex-col gap-1.5", className)}
        >
            {label && <AriaLabel className="text-sm font-medium text-secondary">{label}</AriaLabel>}

            <div className="flex w-max items-center rounded-lg bg-primary shadow-xs ring-1 ring-primary ring-inset">
                <button
                    type="button"
                    aria-label="Diminuir"
                    disabled={isDisabled || value <= min}
                    onClick={() => emitir(value - step)}
                    className={cx(botao, "rounded-l-lg")}
                >
                    <Minus className="size-4" />
                </button>

                <AriaInput
                    inputMode="decimal"
                    aria-label={!label ? (props["aria-label"] ?? "Quantidade") : undefined}
                    className={cx(
                        "w-14 min-w-0 bg-transparent text-center text-md font-medium text-primary tabular-nums outline-hidden disabled:text-disabled",
                        unit && "w-12",
                    )}
                />
                {unit && (
                    <span aria-hidden="true" className="pr-1 text-xs text-tertiary">
                        {unit}
                    </span>
                )}

                <button
                    type="button"
                    aria-label="Aumentar"
                    disabled={isDisabled || value >= max}
                    onClick={() => emitir(value + step)}
                    className={cx(botao, "rounded-r-lg")}
                >
                    <Plus className="size-4" />
                </button>
            </div>
        </AriaTextField>
    );
}
