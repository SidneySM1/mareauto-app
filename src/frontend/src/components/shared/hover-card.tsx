// Popover de CONTEÚDO no hover, para card pequeno cujo texto não cabe dentro (pedido do dono em
// 07/12/2026, sobre os cards da agenda: "o conteúdo não cabe direito dentro").
//
// Por que não o `Tooltip` da base: aquele é bolha escura com texto de 12 px e serve para rótulo
// ("Reenviar convite"). Aqui o conteúdo é uma ficha — nome inteiro, veículo, serviço, mecânico —, e
// ficha em bolha escura minúscula não se lê.
//
// Por que `TooltipTrigger` do react-aria e não `group-hover` em CSS: de graça vêm o atraso de
// abertura (sem isso o popover pisca a cada passagem de mouse pela grade da semana), o fechamento
// no Escape, o reposicionamento quando não cabe na tela e — o que mais importa — abrir também no
// FOCO, para quem navega por teclado. Nada disso existe em `group-hover`.
//
// NO CELULAR NÃO EXISTE HOVER, e isso é proposital: o popover é conveniência de desktop. No toque, o
// card continua levando ao detalhe completo, que é o caminho que sempre existiu. Por isso o conteúdo
// aqui nunca pode ser a ÚNICA via para uma informação.
import type { DOMAttributes, ReactElement, ReactNode } from "react";
import { Focusable as AriaFocusable, Tooltip as AriaTooltip, TooltipTrigger as AriaTooltipTrigger } from "react-aria-components";
import { cx } from "@/utils/cx";

export interface HoverCardProps {
    /** O que aparece no popover. `null`/`undefined` desliga o popover (e não abre vazio). */
    conteudo: ReactNode;
    /** O gatilho: precisa ser UM elemento focável (um `<button>` serve). */
    children: ReactElement<DOMAttributes<HTMLElement>, string>;
    /** Atraso em ms antes de abrir (padrão 400: alto o bastante para não piscar ao atravessar a grade). */
    delay?: number;
    placement?: "top" | "bottom" | "left" | "right" | "top start" | "bottom start";
    className?: string;
}

export function HoverCard({ conteudo, children, delay = 400, placement = "top", className }: HoverCardProps) {
    // Sem conteúdo, nem embrulha: `TooltipTrigger` sem tooltip deixaria um provider inútil na árvore.
    if (conteudo === null || conteudo === undefined || conteudo === false) return <>{children}</>;

    return (
        <AriaTooltipTrigger delay={delay} closeDelay={100}>
            {/* `Focusable` é o que entrega os handlers de hover/foco a um elemento DOM comum — sem
                ele, um `<button>` nativo nunca recebe o gatilho e o popover não abre nunca. */}
            <AriaFocusable>{children}</AriaFocusable>

            <AriaTooltip
                placement={placement}
                offset={8}
                className={({ isEntering }) =>
                    cx(
                        // Superfície CLARA e com sombra: é ficha, não rótulo.
                        "z-50 max-w-80 rounded-xl bg-primary p-3 text-left shadow-lg ring-1 ring-secondary_alt ring-inset",
                        isEntering && "duration-150 ease-out animate-in fade-in",
                        className,
                    )
                }
            >
                {conteudo}
            </AriaTooltip>
        </AriaTooltipTrigger>
    );
}
