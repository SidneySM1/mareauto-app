// Select no visual do Input (Untitled UI), com rótulo, asterisco de obrigatório e dica.
// Popover sem animação de saída (mesmo motivo do modal.tsx).
import type { ReactNode } from "react";
import { Check, ChevronDown } from "@untitledui/icons";
import {
    Button as AriaButton,
    Label as AriaLabel,
    ListBox as AriaListBox,
    ListBoxItem as AriaListBoxItem,
    Popover as AriaPopover,
    Select as AriaSelect,
    SelectValue as AriaSelectValue,
} from "react-aria-components";
import { HintText } from "@/components/base/input/hint-text";
import { Label } from "@/components/base/input/label";
import { cx } from "@/utils/cx";

export interface SelectOption {
    id: string;
    label: string;
    /** Texto em cinza ao lado do rótulo. */
    supportingText?: string;
}

interface SelectProps {
    label: string;
    options: SelectOption[];
    value: string | null;
    onChange: (value: string) => void;
    placeholder?: string;
    isRequired?: boolean;
    isInvalid?: boolean;
    isDisabled?: boolean;
    hint?: ReactNode;
    /** Ícone "?" ao lado do rótulo, com este texto no tooltip. */
    tooltip?: string;
    className?: string;
    /** Rótulo só para leitores de tela (ex.: "Linhas por página" no rodapé da tabela). */
    hideLabel?: boolean;
    /** "sm": compacto (36px), para barras de ferramentas e rodapés. */
    size?: "sm" | "md";
}

export function Select({
    label,
    options,
    value,
    onChange,
    placeholder = "Selecione",
    isRequired,
    isInvalid,
    isDisabled,
    hint,
    tooltip,
    className,
    hideLabel,
    size = "md",
}: SelectProps) {
    return (
        <AriaSelect
            selectedKey={value}
            onSelectionChange={(key) => key !== null && onChange(String(key))}
            isRequired={isRequired}
            isInvalid={isInvalid}
            isDisabled={isDisabled}
            placeholder={placeholder}
            className={cx("flex w-full flex-col gap-1.5", className)}
        >
            {hideLabel ? (
                <AriaLabel className="sr-only">{label}</AriaLabel>
            ) : (
                <Label isRequired={isRequired} isInvalid={isInvalid} tooltip={tooltip}>
                    {label}
                </Label>
            )}
            <AriaButton
                className={cx(
                    "flex w-full cursor-pointer items-center gap-2 rounded-lg bg-primary text-left text-primary shadow-xs ring-1 ring-primary outline-hidden ring-inset focus-visible:ring-2 focus-visible:ring-brand",
                    size === "sm" ? "h-9 px-3 text-sm font-semibold" : "px-3 py-2 text-md",
                    isInvalid && "ring-error_subtle",
                    isDisabled && "cursor-not-allowed opacity-50",
                )}
            >
                <AriaSelectValue className="flex-1 truncate data-[placeholder]:text-placeholder">
                    {({ selectedText, isPlaceholder }) => {
                        const option = options.find((o) => o.label === selectedText);
                        return isPlaceholder ? (
                            placeholder
                        ) : (
                            <span className="flex gap-1.5">
                                <span className="truncate">{selectedText}</span>
                                {option?.supportingText && <span className="truncate text-tertiary">{option.supportingText}</span>}
                            </span>
                        );
                    }}
                </AriaSelectValue>
                <ChevronDown className="size-4 shrink-0 text-fg-quaternary" />
            </AriaButton>
            {hint && <HintText isInvalid={isInvalid}>{hint}</HintText>}
            <AriaPopover offset={4} className="w-(--trigger-width) duration-150 animate-in fade-in zoom-in-95">
                <AriaListBox
                    items={options}
                    className="max-h-64 overflow-y-auto rounded-lg bg-primary p-1.5 shadow-lg ring-1 ring-secondary_alt outline-hidden"
                >
                    {(option) => (
                        <AriaListBoxItem
                            id={option.id}
                            textValue={option.label}
                            className="flex cursor-pointer items-center gap-2 rounded-md px-2.5 py-2 text-md text-primary outline-hidden data-[focused]:bg-primary_hover"
                        >
                            {({ isSelected }) => (
                                <>
                                    <span className="flex flex-1 gap-1.5 truncate">
                                        <span>{option.label}</span>
                                        {option.supportingText && <span className="text-tertiary">{option.supportingText}</span>}
                                    </span>
                                    {isSelected && <Check className="size-4 shrink-0 text-fg-brand-primary" />}
                                </>
                            )}
                        </AriaListBoxItem>
                    )}
                </AriaListBox>
            </AriaPopover>
        </AriaSelect>
    );
}
