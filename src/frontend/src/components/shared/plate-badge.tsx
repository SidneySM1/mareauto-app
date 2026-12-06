// Placa no visual da chapa real (TELAS §4): Mercosul em azul/branco com a faixa superior, antiga em
// cinza. É o elemento que a recepção procura primeiro em qualquer lista, por isso é monoespaçada e
// com contraste alto nos dois temas.
import type { PlateFormat } from "@/lib/api/types";
import { formatPlate } from "@/utils/plate";
import { cx } from "@/utils/cx";

export interface PlateBadgeProps {
    /** Placa normalizada ou formatada; nula/vazia mostra "Sem placa". */
    plate?: string | null;
    format?: PlateFormat | null;
    size?: "sm" | "md" | "lg";
    className?: string;
}

export function PlateBadge({ plate, format, size = "md", className }: PlateBadgeProps) {
    const texto = plate?.trim() ? formatPlate(plate) : null;

    const dimensao = {
        sm: "min-h-6 px-1.5 text-xs",
        md: "min-h-7 px-2 text-sm",
        lg: "min-h-9 px-3 text-md",
    }[size];

    if (!texto) {
        return (
            <span
                className={cx(
                    "inline-flex items-center justify-center rounded-md border border-dashed border-secondary font-medium text-quaternary",
                    dimensao,
                    className,
                )}
            >
                Sem placa
            </span>
        );
    }

    const estrangeira = format === "Foreign";
    const mercosul = format === "Mercosul" || (!format && /^[A-Z]{3}-\d[A-Z]\d{2}$/.test(texto));

    return (
        <span
            aria-label={`Placa ${texto}`}
            className={cx(
                "inline-flex flex-col items-stretch overflow-hidden rounded-md border font-mono font-semibold tabular-nums",
                mercosul ? "border-utility-blue-300" : "border-secondary",
                className,
            )}
        >
            {/* Faixa azul da placa Mercosul: só decoração, escondida do leitor de tela. */}
            {mercosul && <span aria-hidden="true" className="h-1 w-full bg-utility-blue-600" />}
            <span
                className={cx(
                    "inline-flex items-center justify-center tracking-wider",
                    dimensao,
                    mercosul ? "bg-utility-blue-50 text-utility-blue-700" : "bg-secondary text-primary",
                )}
            >
                {texto}
                {estrangeira && <span className="ml-1 text-xs font-normal text-tertiary">· estrangeira</span>}
            </span>
        </span>
    );
}
