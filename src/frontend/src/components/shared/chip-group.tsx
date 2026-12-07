// Grupo de chips selecionáveis (queixas, combustível em 5 chips, prazo, motivo de correção…). Seleção única ou
// múltipla, alvos ≥ 44 px no toque. Baseado no ToggleButtonGroup do react-aria.
import { type FC, useState } from "react";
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
    /**
     * Quebra linha (padrão) ou rola na horizontal.
     *
     * Prefira QUEBRAR. A fila rolável esconde as últimas opções atrás da borda, e ninguém rola um
     * campo que parece terminado — foi o que aconteceu com as cores (11) e com as queixas comuns
     * (até 20): a recepção via quatro e achava que eram quatro. Só vale rolar quando as opções
     * caberem quase todas na primeira tela.
     */
    scroll?: boolean;
    /**
     * Mostra só as N primeiras e um chip "+N mais" que revela o resto.
     *
     * É a saída para lista longa sem esconder nada: quebrar 16 chips de 44 px em 390 px dá umas seis
     * linhas e empurra o campo obrigatório para fora da tela. Com o expansor, três linhas bastam e
     * tudo continua a um toque. Encolher o chip não é opção: abaixo de 44 px o alvo fica pequeno
     * para quem está com a mão suja de graxa.
     */
    maxVisible?: number;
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
    const { options, allowEmpty = true, size = "md", scroll, maxVisible, className } = props;
    const selected = props.multiple ? props.value : props.value ? [props.value] : [];
    const [expandido, setExpandido] = useState(false);

    // Chip ESCOLHIDO nunca fica escondido: se a pessoa marcou o décimo quarto e a tela recarregou,
    // some o que ela escolheu e a lista parece ter perdido a escolha.
    const escondeAlgum = maxVisible !== undefined && !expandido && options.length > maxVisible;
    const temEscolhidoEscondido = escondeAlgum && options.slice(maxVisible).some((o) => selected.includes(o.id));
    const cortar = escondeAlgum && !temEscolhidoEscondido;

    const visiveis = cortar ? options.slice(0, maxVisible) : options;
    const quantosFaltam = options.length - visiveis.length;

    return (
        // O flex é do WRAPPER e o grupo entra com `display: contents`, para que os chips e o "+N mais"
        // quebrem linha na mesma grade. O expansor não pode ser filho do ToggleButtonGroup: lá ele
        // viraria item da coleção do react-aria e entraria na seleção e na navegação por setas.
        <div className={cx("flex gap-2", scroll ? "-mx-4 scrollbar-hide! overflow-x-auto px-4" : "flex-wrap", className)}>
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
                className="contents"
            >
                {visiveis.map(({ id, label, icon: Icon, isDisabled }) => (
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

            {quantosFaltam > 0 && (
                <button
                    type="button"
                    onClick={() => setExpandido(true)}
                    className={cx(
                        "flex shrink-0 cursor-pointer items-center gap-1.5 rounded-full bg-secondary font-medium whitespace-nowrap text-secondary ring-1 ring-secondary outline-focus-ring transition ring-inset",
                        "hover:bg-primary_hover focus-visible:outline-2 focus-visible:outline-offset-2",
                        size === "md" ? "min-h-11 px-4 text-sm" : "min-h-9 px-3 text-sm",
                    )}
                >
                    +{quantosFaltam} mais
                </button>
            )}
        </div>
    );
}
