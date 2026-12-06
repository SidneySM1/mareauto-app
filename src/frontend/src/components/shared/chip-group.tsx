// Grupo de chips selecionáveis (queixas, combustível em 5 chips, prazo, motivo de correção…). Seleção única ou
// múltipla, alvos ≥ 44 px no toque. Baseado no ToggleButtonGroup do react-aria.
import type { FC } from "react";
import { ToggleButton as AriaToggleButton, ToggleButtonGroup as AriaToggleButtonGroup } from "react-aria-components";
import { cx } from "@/utils/cx";

export interface ChipOption {
    id: string;
    label: string;
    icon?: FC<{ className?: string }>;
    isDisabled?: boolean;
}

interface ChipGroupBase {
    options: ChipOption[];
    "aria-label": string;
    /** Permite desmarcar tudo (padrão: true). */
    allowEmpty?: boolean;
    size?: "sm" | "md";
    /** Quebra linha (padrão) ou rola na horizontal. */
    scroll?: boolean;
    className?: string;
}

interface SingleProps extends ChipGroupBase {
    multiple?: false;
    value: string | null;
    onChange: (value: string | null) => void;
}

interface MultipleProps extends ChipGroupBase {
    multiple: true;
    value: string[];
    onChange: (value: string[]) => void;
}

export type ChipGroupProps = SingleProps | MultipleProps;

export function ChipGroup(props: ChipGroupProps) {
    const { options, allowEmpty = true, size = "md", scroll, className } = props;
    const selected = props.multiple ? props.value : props.value ? [props.value] : [];

    return (
        <AriaToggleButtonGroup
            aria-label={props["aria-label"]}
            selectionMode={props.multiple ? "multiple" : "single"}
            disallowEmptySelection={!allowEmpty}
            selectedKeys={selected}
            onSelectionChange={(keys) => {
                const list = [...keys].map(String);
                if (props.multiple) props.onChange(list);
                else props.onChange(list[0] ?? null);
            }}
            className={cx("flex gap-2", scroll ? "-mx-4 scrollbar-hide! overflow-x-auto px-4" : "flex-wrap", className)}
        >
            {options.map(({ id, label, icon: Icon, isDisabled }) => (
                <AriaToggleButton
                    key={id}
                    id={id}
                    isDisabled={isDisabled}
                    className={cx(
                        "flex shrink-0 cursor-pointer items-center gap-1.5 rounded-full bg-primary font-medium whitespace-nowrap text-secondary ring-1 ring-primary outline-focus-ring transition duration-100 ease-linear ring-inset",
                        "hover:bg-primary_hover focus-visible:outline-2 focus-visible:outline-offset-2",
                        "selected:bg-brand-primary selected:text-brand-secondary selected:ring-brand",
                        "disabled:cursor-not-allowed disabled:opacity-50",
                        size === "md" ? "min-h-11 px-4 text-sm" : "min-h-9 px-3 text-sm",
                    )}
                >
                    {Icon && <Icon className="size-4" />}
                    {label}
                </AriaToggleButton>
            ))}
        </AriaToggleButtonGroup>
    );
}
