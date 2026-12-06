// Painel lateral (slide-out da Untitled UI): entra pela direita, 560px, cabeçalho com título,
// subtítulo e X, conteúdo com rolagem e rodapé opcional. Fecha no X, no Esc e clicando fora.
// Fecha deslizando para a direita: com isOpen false, continua na tela até a saída terminar. Quem chama precisa
// passar isOpen em vez de deixar de renderizar o Drawer (aí não há o que animar).
import { type ReactNode, useEffect, useState } from "react";
import { cx } from "@/utils/cx";
import { XClose } from "@untitledui/icons";
import { Dialog as AriaDialog, Heading as AriaHeading, Modal as AriaModal, ModalOverlay as AriaModalOverlay } from "react-aria-components";

interface DrawerProps {
    isOpen: boolean;
    onClose: () => void;
    title: ReactNode;
    subtitle?: ReactNode;
    /** Logo abaixo do cabeçalho, fora da rolagem (ex.: abas ou etapas). */
    toolbar?: ReactNode;
    footer?: ReactNode;
    /** false enquanto salva: não fecha clicando fora nem no Esc. */
    isDismissable?: boolean;
    /** false: o conteúdo não rola inteiro; quem usa escolhe a parte que rola (ex.: só as mensagens de uma conversa). */
    scrollContent?: boolean;
    children: ReactNode;
}

/** Mesma duração da entrada (duration-300). */
const EXIT_MS = 300;

export function Drawer({ isOpen, onClose, title, subtitle, toolbar, footer, isDismissable = true, scrollContent = true, children }: DrawerProps) {
    // Sem o "exiting" do react-aria (ver modals/modal.tsx): o overlay fica montado com isOpen fixo e a saída é animada aqui
    const [mounted, setMounted] = useState(isOpen);
    const closing = mounted && !isOpen;

    useEffect(() => {
        if (isOpen) return setMounted(true);
        const timer = window.setTimeout(() => setMounted(false), EXIT_MS);
        return () => window.clearTimeout(timer);
    }, [isOpen]);

    if (!isOpen && !mounted) return null;

    return (
        <AriaModalOverlay
            isOpen
            isDismissable={isDismissable && !closing}
            isKeyboardDismissDisabled={!isDismissable || closing}
            onOpenChange={(open) => !open && !closing && onClose()}
            className={cx(
                "fixed inset-0 z-50 flex justify-end transition-colors duration-300 ease-out",
                // Ao fechar, some só a cor do fundo: um fade-out do overlay inteiro apagaria o painel (filho dele) no meio do caminho
                closing ? "pointer-events-none bg-transparent" : "animate-in bg-overlay/70 fade-in",
            )}
        >
            <AriaModal
                className={cx(
                    "h-dvh w-full max-w-[560px] outline-hidden duration-300 ease-out",
                    closing ? "animate-out fill-mode-forwards slide-out-to-right" : "animate-in slide-in-from-right",
                )}
            >
                <AriaDialog className="flex h-full flex-col bg-primary shadow-xl outline-hidden dark:ring-1 dark:ring-secondary_alt">
                    <header className="relative flex flex-col gap-0.5 border-b border-secondary p-6 pr-14">
                        <AriaHeading slot="title" className="text-lg font-semibold text-primary">
                            {title}
                        </AriaHeading>
                        {subtitle && <p className="text-sm text-tertiary">{subtitle}</p>}
                        <button
                            type="button"
                            aria-label="Fechar"
                            onClick={onClose}
                            className="absolute top-3 right-3 flex size-9 cursor-pointer items-center justify-center rounded-lg text-fg-quaternary outline-focus-ring hover:bg-primary_hover hover:text-fg-quaternary_hover focus-visible:outline-2"
                        >
                            <XClose className="size-5" />
                        </button>
                    </header>
                    {toolbar}
                    <div className={cx("flex min-h-0 flex-1 flex-col gap-5 p-6", scrollContent && "overflow-y-auto")}>{children}</div>
                    {footer && <footer className="flex justify-end gap-3 border-t border-secondary px-6 py-4">{footer}</footer>}
                </AriaDialog>
            </AriaModal>
        </AriaModalOverlay>
    );
}

/** Seção com título dentro do painel. */
export function DrawerSection({ title, children }: { title: string; children: ReactNode }) {
    return (
        <section className="flex flex-col gap-4">
            <h3 className="text-md font-semibold text-primary">{title}</h3>
            {children}
        </section>
    );
}

/** Linha rótulo e valor (componente "Linha de detalhe" do Figma). */
export function DetailRow({ label, children }: { label: string; children: ReactNode }) {
    return (
        <div className="flex items-start gap-4">
            <p className="w-[150px] shrink-0 text-sm text-tertiary">{label}</p>
            <div className="min-w-0 flex-1 text-sm font-medium text-primary">{children}</div>
        </div>
    );
}

export const DrawerDivider = () => <hr className="border-t border-dashed border-secondary" />;

/** Abas do painel (sublinhadas, logo abaixo do cabeçalho). */
export function DrawerTabs<T extends string>({ tabs, value, onChange }: { tabs: { id: T; label: string }[]; value: T; onChange: (id: T) => void }) {
    return (
        <div role="tablist" className="flex gap-3 border-b border-secondary px-6">
            {tabs.map((tab) => (
                <button
                    key={tab.id}
                    type="button"
                    role="tab"
                    aria-selected={tab.id === value}
                    onClick={() => onChange(tab.id)}
                    className={
                        tab.id === value
                            ? "-mb-px cursor-pointer border-b-2 border-fg-brand-primary_alt px-1 pt-3 pb-2.5 text-sm font-semibold text-brand-secondary"
                            : "-mb-px cursor-pointer border-b-2 border-transparent px-1 pt-3 pb-2.5 text-sm font-semibold text-quaternary hover:border-fg-brand-primary_alt/40 hover:text-brand-secondary"
                    }
                >
                    {tab.label}
                </button>
            ))}
        </div>
    );
}
