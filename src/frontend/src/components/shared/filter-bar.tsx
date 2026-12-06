// Barra de filtro segmentada e rolável (TELAS §3.3/§3.4): chips de status com contadores, um selecionado.
// À direita (ou abaixo, no mobile) cabem outros controles via `children`. Alvos ≥ 44 px no toque.
import type { FC, ReactNode } from "react";
import { ToggleButton as AriaToggleButton, ToggleButtonGroup as AriaToggleButtonGroup } from "react-aria-components";
import { cx } from "@/utils/cx";

export interface FilterOption {
    id: string;
    label: string;
    count?: number;
    icon?: FC<{ className?: string }>;
    isDisabled?: boolean;
}

export interface FilterBarProps {
    options: FilterOption[];
    value: string;
    onChange: (id: string) => void;
    "aria-label": string;
    /** Controles extras (Select de mecânico, busca local…). */
    children?: ReactNode;
    /** Fixa no topo ao rolar. */
    sticky?: boolean;
    /** Estilo: "chips" (pílulas, padrão) ou "tabs" (trilho). */
    variant?: "chips" | "tabs";
    className?: string;
}

export function FilterBar({ options, value, onChange, children, sticky, variant = "chips", className, ...props }: FilterBarProps) {
    return (
        <div
            className={cx(
                "flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between",
                sticky && "sticky top-14 z-20 -mx-4 bg-primary/95 px-4 py-2 backdrop-blur lg:top-0 lg:-mx-8 lg:px-8",
                className,
            )}
        >
            <AriaToggleButtonGroup
                aria-label={props["aria-label"]}
                selectionMode="single"
                disallowEmptySelection
                selectedKeys={[value]}
                onSelectionChange={(keys) => {
                    const key = [...keys][0];
                    if (key !== undefined) onChange(String(key));
                }}
                className={cx(
                    "-mx-4 scrollbar-hide! flex max-w-[calc(100%+2rem)] items-center gap-2 overflow-x-auto px-4 sm:mx-0 sm:max-w-full sm:px-0",
                    variant === "tabs" && "gap-0.5 rounded-lg border border-secondary bg-secondary_alt p-0.5 sm:w-max",
                )}
            >
                {options.map(({ id, label, count, icon: Icon, isDisabled }) => (
                    <AriaToggleButton
                        key={id}
                        id={id}
                        isDisabled={isDisabled}
                        className={cx(
                            "flex min-h-11 shrink-0 cursor-pointer items-center gap-1.5 px-3.5 text-sm font-semibold whitespace-nowrap outline-focus-ring transition duration-100 ease-linear focus-visible:outline-2 focus-visible:outline-offset-2 lg:min-h-9",
                            "disabled:cursor-not-allowed disabled:opacity-50",
                            variant === "chips"
                                ? "rounded-full bg-primary text-secondary ring-1 ring-primary ring-inset hover:bg-primary_hover selected:bg-brand-solid selected:text-white selected:ring-0"
                                : "rounded-lg border border-transparent text-quaternary hover:text-secondary selected:border-primary selected:bg-primary_alt selected:text-secondary selected:shadow-xs",
                        )}
                    >
                        {Icon && <Icon className="size-4" />}
                        {label}
                        {count !== undefined && (
                            <span
                                className={cx(
                                    "rounded-full px-1.5 text-xs tabular-nums",
                                    variant === "chips" ? "bg-secondary in-data-selected:bg-white/25" : "bg-secondary",
                                )}
                            >
                                {count}
                            </span>
                        )}
                    </AriaToggleButton>
                ))}
            </AriaToggleButtonGroup>
            {children && <div className="flex flex-wrap items-center gap-2">{children}</div>}
        </div>
    );
}
