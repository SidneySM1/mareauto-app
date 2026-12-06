// Campo de quilometragem (VEI-06). Máscara de milhar em pt-BR ("146.900"), teclado numérico no
// celular e AVISO não bloqueante quando o km é menor que o último registrado — nunca um erro que
// impeça salvar (decisão PLANO §6.33). Quem usa decide se pede o motivo da correção.
import type { ChangeEvent } from "react";
import { Speedometer02 } from "@untitledui/icons";
import { Input } from "@/components/base/input/input";
import { formatKm, kmLowerWarning, maskKm, parseKm } from "@/utils/km";

export interface KmInputProps {
    /** Valor em km (inteiro) ou null quando vazio. */
    value: number | null;
    onChange: (km: number | null) => void;
    label?: string;
    /** Último km conhecido: gera o aviso e aparece como dica ("Último: 146.900 km"). */
    lastKm?: number | null;
    hint?: string;
    error?: string | null;
    isRequired?: boolean;
    isDisabled?: boolean;
    autoFocus?: boolean;
    size?: "md" | "lg";
    className?: string;
}

export function KmInput({
    value,
    onChange,
    label = "Quilometragem",
    lastKm,
    hint,
    error,
    isRequired,
    isDisabled,
    autoFocus,
    size = "md",
    className,
}: KmInputProps) {
    const aviso = error ? null : kmLowerWarning(value, lastKm);
    const dica =
        error ??
        aviso ??
        hint ??
        (lastKm !== null && lastKm !== undefined ? `Último registro: ${formatKm(lastKm)}` : undefined);

    function handleChange(entrada: ChangeEvent<HTMLInputElement> | string) {
        const bruto = typeof entrada === "string" ? entrada : entrada.target.value;
        onChange(parseKm(maskKm(bruto)));
    }

    return (
        <Input
            label={label}
            placeholder="0"
            // A máscara é aplicada na exibição; o estado continua inteiro.
            value={value === null || value === undefined ? "" : maskKm(String(value))}
            onChange={handleChange}
            icon={Speedometer02}
            size={size === "lg" ? "lg" : "md"}
            inputMode="numeric"
            autoComplete="off"
            autoFocus={autoFocus}
            isRequired={isRequired}
            isDisabled={isDisabled}
            isInvalid={!!error}
            hint={dica}
            // O aviso de km menor é informativo (amarelo do hint comum), não vermelho de erro.
            inputClassName="tabular-nums"
            className={className}
        />
    );
}
