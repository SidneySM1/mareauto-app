// Campo de placa (VEI-01). Máscara dos DOIS formatos na mesma caixa: a 5ª posição aceita letra
// (Mercosul `AAA9A99`) ou dígito (antiga `AAA9999`), e o hífen entra sozinho depois da 3ª letra.
// Contrato PLANO §3.23: `{ value, onChange(normalized, format), onComplete(plate), allowNone }`.
import { type ChangeEvent, useEffect, useRef, useState } from "react";
import { Car01 } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Input } from "@/components/base/input/input";
import type { PlateFormat } from "@/lib/api/types";
import { PLATE_FORMAT_LABELS } from "@/lib/labels/veiculos";
import { formatPlate, isPlateComplete, isValidPlate, maskPlate, normalizePlate, plateFormat } from "@/utils/plate";

export interface PlateInputProps {
    /** Placa normalizada (sem hífen) ou vazia. */
    value: string;
    /** Chamado a cada tecla com a placa normalizada e o formato detectado. */
    onChange: (normalized: string, format: PlateFormat) => void;
    /** Chamado quando os 7 caracteres formam uma placa válida — é o gatilho da busca/consulta. */
    onComplete?: (plate: string) => void;
    /** Mostra o botão "Sem placa (zero km)" — veículo novo entra sem placa (VEI-01). */
    allowNone?: boolean;
    /** Ativo quando `allowNone` e a pessoa marcou "sem placa". */
    isNone?: boolean;
    onNoneChange?: (isNone: boolean) => void;
    label?: string;
    hint?: string;
    /** Mensagem de erro; substitui o `hint`. */
    error?: string | null;
    isDisabled?: boolean;
    isRequired?: boolean;
    autoFocus?: boolean;
    /** Caixa grande (wizard em 390px). */
    size?: "md" | "lg";
    className?: string;
}

export function PlateInput({
    value,
    onChange,
    onComplete,
    allowNone,
    isNone,
    onNoneChange,
    label = "Placa",
    hint,
    error,
    isDisabled,
    isRequired,
    autoFocus,
    size = "md",
    className,
}: PlateInputProps) {
    // Texto com máscara é estado local; o valor que sai é sempre normalizado.
    const [texto, setTexto] = useState(() => formatPlate(value));
    // Evita disparar onComplete duas vezes para a mesma placa (ex.: ao perder e ganhar foco).
    const ultimaCompleta = useRef<string | null>(null);

    useEffect(() => {
        const normalizado = normalizePlate(value);
        if (normalizado !== normalizePlate(texto)) setTexto(formatPlate(normalizado));
        // `texto` de propósito fora das dependências: ele é o espelho local do `value`.
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [value]);

    function handleChange(event: ChangeEvent<HTMLInputElement> | string) {
        const bruto = typeof event === "string" ? event : event.target.value;
        const mascarado = maskPlate(bruto);
        setTexto(mascarado);

        const normalizado = normalizePlate(mascarado);
        const formato: PlateFormat = plateFormat(normalizado) ?? (normalizado.length > 0 ? "Foreign" : "None");
        onChange(normalizado, formato);

        if (isPlateComplete(normalizado) && isValidPlate(normalizado)) {
            if (ultimaCompleta.current !== normalizado) {
                ultimaCompleta.current = normalizado;
                onComplete?.(normalizado);
            }
        } else {
            ultimaCompleta.current = null;
        }
    }

    const formatoDetectado = plateFormat(value);
    const incompleta = texto.length > 0 && !isValidPlate(value);

    return (
        <div className={className}>
            <Input
                label={label}
                placeholder="ABC-1D23"
                value={isNone ? "" : texto}
                onChange={handleChange}
                icon={Car01}
                size={size === "lg" ? "lg" : "md"}
                autoFocus={autoFocus}
                isDisabled={isDisabled || isNone}
                isRequired={isRequired && !isNone}
                isInvalid={!!error}
                autoCorrect="off"
                spellCheck="false"
                // Teclado alfanumérico no celular: a placa mistura letra e número.
                inputMode="text"
                maxLength={8}
                hint={error ?? hint ?? (incompleta ? "Faltam caracteres. Use AAA-9999 ou AAA1B23." : undefined)}
                // `uppercase` na classe faz o papel do autoCapitalize (que o TextField não repassa).
                inputClassName={size === "lg" ? "text-lg font-semibold tracking-[0.12em] uppercase" : "font-medium tracking-wider uppercase"}
                wrapperClassName={size === "lg" ? "min-h-12" : undefined}
            />

            <div className="mt-2 flex min-h-6 flex-wrap items-center gap-2">
                {formatoDetectado && !isNone && (
                    <Badge color={formatoDetectado === "Mercosul" ? "blue" : "gray"} size="sm" type="pill-color">
                        {PLATE_FORMAT_LABELS[formatoDetectado]}
                    </Badge>
                )}
                {allowNone && (
                    <button
                        type="button"
                        onClick={() => {
                            const proximo = !isNone;
                            onNoneChange?.(proximo);
                            if (proximo) {
                                setTexto("");
                                ultimaCompleta.current = null;
                                onChange("", "None");
                            }
                        }}
                        className="min-h-11 cursor-pointer text-sm font-semibold text-brand-secondary underline-offset-2 hover:underline"
                    >
                        {isNone ? "Informar a placa" : "Sem placa (zero km)"}
                    </button>
                )}
            </div>
        </div>
    );
}
