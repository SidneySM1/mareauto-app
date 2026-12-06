// Folha inferior (mobile) que vira um modal centralizado a partir de `sm`. Contrato PLANO §3.23:
// `BottomSheet { open, onClose, title, children, footer }`. Rodapé sticky acima da safe-area.
// Sem animação de saída (mesmo motivo de modals/modal.tsx): com `open=false` sai da árvore na hora.
import type { ReactNode } from "react";
import { XClose } from "@untitledui/icons";
import { Dialog as AriaDialog, Heading as AriaHeading, Modal as AriaModal, ModalOverlay as AriaModalOverlay } from "react-aria-components";
import { cx } from "@/utils/cx";

export interface BottomSheetProps {
    open: boolean;
    onClose: () => void;
    title?: ReactNode;
    description?: ReactNode;
    children: ReactNode;
    footer?: ReactNode;
    /** "auto" (conteúdo), "tall" (85% da tela — ex.: MatchSheet) ou "full". */
    size?: "auto" | "tall" | "full";
    /** false enquanto salva: não fecha clicando fora nem no Esc. */
    isDismissable?: boolean;
    /** Largura no desktop (padrão 480 px). */
    desktopWidthClassName?: string;
    className?: string;
    "aria-label"?: string;
}

export function BottomSheet({
    open,
    onClose,
    title,
    description,
    children,
    footer,
    size = "auto",
    isDismissable = true,
    desktopWidthClassName = "sm:max-w-[480px]",
    className,
    ...props
}: BottomSheetProps) {
    if (!open) return null;

    return (
        <AriaModalOverlay
            isOpen
            isDismissable={isDismissable}
            isKeyboardDismissDisabled={!isDismissable}
            onOpenChange={(isOpen) => !isOpen && onClose()}
            className="fixed inset-0 z-50 flex items-end justify-center bg-overlay/70 outline-hidden duration-200 ease-out animate-in fade-in sm:items-center sm:p-6"
        >
            <AriaModal
                className={cx(
                    "flex w-full flex-col overflow-hidden rounded-t-2xl bg-primary shadow-xl outline-hidden duration-300 ease-out animate-in slide-in-from-bottom sm:rounded-2xl sm:slide-in-from-bottom-0 sm:zoom-in-95 dark:ring-1 dark:ring-secondary_alt",
                    size === "auto" && "max-h-[92dvh] sm:max-h-[85dvh]",
                    size === "tall" && "h-[85dvh] sm:h-auto sm:max-h-[85dvh]",
                    size === "full" && "h-dvh rounded-t-none sm:h-auto sm:max-h-[90dvh] sm:rounded-2xl",
                    desktopWidthClassName,
                    className,
                )}
            >
                <AriaDialog aria-label={!title ? props["aria-label"] : undefined} className="flex min-h-0 flex-1 flex-col outline-hidden">
                    {/* Pegador (só mobile) */}
                    <div className="flex justify-center pt-2.5 sm:hidden" aria-hidden="true">
                        <span className="h-1 w-10 rounded-full bg-quaternary" />
                    </div>
                    {(title || description) && (
                        <header className="flex items-start gap-3 px-4 pt-3 pb-3 sm:px-6 sm:pt-5">
                            <div className="min-w-0 flex-1">
                                {title && (
                                    <AriaHeading slot="title" className="text-lg font-semibold text-primary">
                                        {title}
                                    </AriaHeading>
                                )}
                                {description && <p className="mt-0.5 text-sm text-tertiary">{description}</p>}
                            </div>
                            <button
                                type="button"
                                onClick={onClose}
                                aria-label="Fechar"
                                className="-mt-1 -mr-2 flex size-11 shrink-0 items-center justify-center rounded-lg text-fg-quaternary outline-focus-ring transition hover:bg-primary_hover hover:text-fg-quaternary_hover focus-visible:outline-2"
                            >
                                <XClose className="size-5" />
                            </button>
                        </header>
                    )}
                    <div className={cx("min-h-0 flex-1 overflow-y-auto px-4 sm:px-6", !title && "pt-3", !footer && "pb-4 pb-safe sm:pb-6")}>{children}</div>
                    {footer && (
                        <footer className="sticky bottom-0 border-t border-secondary bg-primary px-4 pt-3 pb-safe sm:px-6 sm:pb-5">
                            <div className="pb-3 sm:pb-0">{footer}</div>
                        </footer>
                    )}
                </AriaDialog>
            </AriaModal>
        </AriaModalOverlay>
    );
}
