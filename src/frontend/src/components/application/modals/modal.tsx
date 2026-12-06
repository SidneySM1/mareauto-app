import type { DialogProps as AriaDialogProps, ModalOverlayProps as AriaModalOverlayProps } from "react-aria-components";
import { Dialog as AriaDialog, DialogTrigger as AriaDialogTrigger, Modal as AriaModal, ModalOverlay as AriaModalOverlay } from "react-aria-components";
import { cx } from "@/utils/cx";

export const DialogTrigger = AriaDialogTrigger;

// Animação só de ENTRADA, em classe fixa (não em `state.isEntering`), e nenhuma
// de saída. Motivo: ao fechar, o react-aria espera terminar toda animação que
// estiver rodando antes de desmontar o modal, e engole o erro se ela for
// cancelada (useExitAnimation). Com a entrada presa ao isEntering, fechar
// durante a entrada removia a classe, cancelava a animação e o modal ficava
// preso na tela em "exiting" até o próximo clique. Classe fixa nunca é
// cancelada: no pior caso, o fechamento espera o fim da entrada (300ms).
//
// E, controlado (isOpen), o overlay sai da árvore assim que isOpen vira false,
// sem passar pelo estado "exiting": em alguns navegadores a animação não
// avançava e o modal só sumia no clique seguinte.
export const ModalOverlay = (props: AriaModalOverlayProps) => {
    if (props.isOpen === false) return null;

    return (
        <AriaModalOverlay
            {...props}
            className={(state) =>
                cx(
                    "fixed inset-0 z-50 flex min-h-dvh w-full items-end justify-center overflow-y-auto bg-overlay/70 px-4 pt-4 pb-[clamp(16px,8vh,64px)] outline-hidden sm:items-center sm:justify-center sm:p-8",
                    "duration-300 ease-out animate-in fade-in",
                    typeof props.className === "function" ? props.className(state) : props.className,
                )
            }
        />
    );
};

export const Modal = (props: AriaModalOverlayProps) => (
    <AriaModal
        {...props}
        className={(state) =>
            cx(
                "max-h-full w-full align-middle outline-hidden max-sm:overflow-y-auto max-sm:rounded-xl",
                "duration-300 ease-out animate-in zoom-in-95",
                typeof props.className === "function" ? props.className(state) : props.className,
            )
        }
    />
);

export const Dialog = (props: AriaDialogProps) => (
    <AriaDialog
        {...props}
        className={cx(
            "flex w-full items-center justify-center outline-hidden",
            // Modo escuro: o painel (filho direto) ganha a borda fina dos painéis flutuantes
            // da Untitled UI (ring-1 ring-secondary_alt, como dropdown e date picker). No
            // escuro é neutral-800, a mesma cor do divisor (border-secondary) do rodapé.
            "dark:*:ring-1 dark:*:ring-secondary_alt",
            props.className,
        )}
    />
);
