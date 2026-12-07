// Controle de estado do item de checklist (TELAS §4): OK · Atenção · Trocar · Ausente.
//
// Chama-se "tri-state" pelo gesto do mecânico (está bom / olha isso / troca), mas aceita os quatro
// estados de `ChecklistState` — "Ausente" existe porque falta de item (estepe, macaco, triângulo) é
// achado de entrada e precisa ser registrado.
//
// Botões de 56 px lado a lado: a tela é usada com a mão suja e com luva, no celular. Nada depende de
// hover, e a cor nunca é a única pista — cada botão tem rótulo e ícone.
import type { FC } from "react";
import { AlertTriangle, Check, HelpCircle, Repeat04 } from "@untitledui/icons";
import { ToggleButton as AriaToggleButton, ToggleButtonGroup as AriaToggleButtonGroup } from "react-aria-components";
import type { ChecklistState } from "@/lib/api/types";
import { CHECKLIST_STATE_LABELS, CHECKLIST_STATE_ORDER } from "@/lib/labels/execucao";
import { cx } from "@/utils/cx";

export interface TriStateControlProps {
    value: ChecklistState;
    onChange: (estado: ChecklistState) => void;
    /** Estados oferecidos; por padrão OK · Atenção · Trocar · Ausente. */
    states?: ChecklistState[];
    isDisabled?: boolean;
    /** Rótulo para leitores de tela (normalmente o nome do item). */
    "aria-label": string;
    /** "md" (56 px, padrão do pátio) ou "sm" (44 px, para listas densas no desktop). */
    size?: "sm" | "md";
    className?: string;
}

const ICONES: Record<ChecklistState, FC<{ className?: string }>> = {
    Ok: Check,
    Attention: AlertTriangle,
    Replace: Repeat04,
    Missing: HelpCircle,
    NotChecked: HelpCircle,
};

/** Cada estado pinta o botão selecionado com o próprio token semântico. */
const SELECIONADO: Record<ChecklistState, string> = {
    Ok: "selected:bg-success-solid selected:text-white selected:ring-success",
    Attention: "selected:bg-warning-solid selected:text-white selected:ring-warning",
    Replace: "selected:bg-error-solid selected:text-white selected:ring-error",
    Missing: "selected:bg-error-solid selected:text-white selected:ring-error",
    NotChecked: "selected:bg-tertiary selected:text-secondary",
};

export function TriStateControl({
    value,
    onChange,
    states = CHECKLIST_STATE_ORDER,
    isDisabled,
    size = "md",
    className,
    ...props
}: TriStateControlProps) {
    return (
        <AriaToggleButtonGroup
            aria-label={props["aria-label"]}
            selectionMode="single"
            disallowEmptySelection={false}
            isDisabled={isDisabled}
            selectedKeys={value === "NotChecked" ? [] : [value]}
            onSelectionChange={(keys) => {
                const escolhido = [...keys][0];
                // Tocar de novo no estado atual desmarca: volta para "não verificado", que é o que o
                // mecânico quer quando marcou errado.
                onChange(escolhido === undefined ? "NotChecked" : (String(escolhido) as ChecklistState));
            }}
            className={cx("grid grid-cols-4 gap-2", className)}
        >
            {states.map((estado) => {
                const Icone = ICONES[estado];
                return (
                    <AriaToggleButton
                        key={estado}
                        id={estado}
                        className={cx(
                            "flex cursor-pointer flex-col items-center justify-center gap-1 rounded-xl bg-primary font-semibold text-secondary ring-1 ring-primary outline-focus-ring transition duration-100 ease-linear ring-inset",
                            "hover:bg-primary_hover focus-visible:outline-2 focus-visible:outline-offset-2",
                            "disabled:cursor-not-allowed disabled:opacity-50",
                            SELECIONADO[estado],
                            size === "md" ? "min-h-14 px-1 text-xs" : "min-h-11 px-1 text-xs",
                        )}
                    >
                        <Icone className="size-5 shrink-0" />
                        <span className="leading-tight">{CHECKLIST_STATE_LABELS[estado]}</span>
                    </AriaToggleButton>
                );
            })}
        </AriaToggleButtonGroup>
    );
}
