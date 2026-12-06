// Abas no estilo "button minimal" da Untitled UI (Figma "Abas"): trilho cinza com borda e a aba
// ativa em branco com borda e sombra. Por baixo é o ToggleButtonGroup do react-aria (seleção única).
import type { ReactNode } from "react";
import { ToggleButton as AriaToggleButton, ToggleButtonGroup as AriaToggleButtonGroup } from "react-aria-components";
import { cx } from "@/utils/cx";

interface ButtonTabsProps {
    "aria-label": string;
    selectedKey: string;
    onSelectionChange: (key: string) => void;
    className?: string;
    children: ReactNode;
}

export const ButtonTabs = ({ selectedKey, onSelectionChange, className, children, ...props }: ButtonTabsProps) => (
    <AriaToggleButtonGroup
        {...props}
        selectionMode="single"
        disallowEmptySelection
        selectedKeys={[selectedKey]}
        onSelectionChange={(keys) => {
            const key = [...keys][0];
            if (key !== undefined) onSelectionChange(String(key));
        }}
        className={cx(
            "scrollbar-hide! flex w-max max-w-full items-center gap-0.5 overflow-x-auto rounded-lg border border-secondary bg-secondary_alt",
            className,
        )}
    >
        {children}
    </AriaToggleButtonGroup>
);

interface ButtonTabProps {
    id: string;
    isDisabled?: boolean;
    children: ReactNode;
}

export const ButtonTab = ({ id, isDisabled, children }: ButtonTabProps) => (
    <AriaToggleButton
        id={id}
        isDisabled={isDisabled}
        className={cx(
            "flex h-9 shrink-0 cursor-pointer items-center justify-center rounded-lg border border-transparent px-3 text-sm font-semibold whitespace-nowrap text-quaternary outline-focus-ring transition duration-100 ease-linear",
            "hover:text-secondary focus-visible:outline-2 focus-visible:outline-offset-2",
            "selected:border-primary selected:bg-primary_alt selected:text-secondary selected:shadow-xs",
            "disabled:cursor-not-allowed disabled:opacity-50 disabled:hover:text-quaternary",
        )}
    >
        {children}
    </AriaToggleButton>
);
