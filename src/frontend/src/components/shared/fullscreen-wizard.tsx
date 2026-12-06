// Assistente em tela cheia (TELAS §3.5, §3.8, §3.9): sem sidebar nem barra inferior; StepHeader (fechar, título,
// "2 de 5", progresso) + conteúdo rolável + StepFooter sticky (Voltar / Continuar / Pular). No desktop, formulário
// de 560 px à esquerda e `aside` (prévia/resumo) à direita. Esc chama `onClose` (a confirmação é de quem usa).
import { type ReactNode, useEffect } from "react";
import { ArrowLeft, XClose } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { cx } from "@/utils/cx";

export interface WizardStep {
    key: string;
    label: string;
    optional?: boolean;
}

export interface FullscreenWizardProps {
    steps: WizardStep[];
    /** Índice do passo atual (0-based). */
    current: number;
    onNext: () => void;
    onBack: () => void;
    onClose: () => void;
    /** Chamado no "Pular" (só aparece quando o passo é `optional`). */
    onSkip?: () => void;
    /** Rodapé próprio no lugar do padrão. */
    footer?: ReactNode;
    /** Título fixo no cabeçalho (padrão: rótulo do passo). */
    title?: string;
    canNext?: boolean;
    nextLabel?: string;
    /** Rótulo do botão no último passo (padrão "Concluir"). */
    finishLabel?: string;
    isLoading?: boolean;
    /** Coluna direita no desktop (prévia do veículo, resumo progressivo). */
    aside?: ReactNode;
    children: ReactNode;
    className?: string;
}

export function FullscreenWizard({
    steps,
    current,
    onNext,
    onBack,
    onClose,
    onSkip,
    footer,
    title,
    canNext = true,
    nextLabel = "Continuar",
    finishLabel = "Concluir",
    isLoading,
    aside,
    children,
    className,
}: FullscreenWizardProps) {
    const step = steps[current];
    const total = steps.length;
    const isLast = current === total - 1;

    // Trava a rolagem da página por baixo e trata o Esc
    useEffect(() => {
        const previous = document.body.style.overflow;
        document.body.style.overflow = "hidden";
        const onKeyDown = (event: KeyboardEvent) => {
            if (event.key === "Escape") {
                event.preventDefault();
                onClose();
            }
        };
        document.addEventListener("keydown", onKeyDown);
        return () => {
            document.body.style.overflow = previous;
            document.removeEventListener("keydown", onKeyDown);
        };
    }, [onClose]);

    return (
        <div role="dialog" aria-modal="true" aria-label={title ?? step?.label} className={cx("fixed inset-0 z-40 flex flex-col bg-primary", className)}>
            <StepHeader title={title ?? step?.label ?? ""} current={current} total={total} onClose={onClose} onBack={current > 0 ? onBack : undefined} />

            <div className="flex min-h-0 flex-1 flex-col lg:flex-row">
                <div className="flex min-h-0 flex-1 flex-col">
                    <div className="min-h-0 flex-1 overflow-y-auto">
                        <div className="mx-auto w-full max-w-[560px] px-4 py-6 lg:px-8">{children}</div>
                    </div>
                    {footer ?? (
                        <StepFooter>
                            {step?.optional && onSkip && (
                                <Button color="tertiary" size="lg" onClick={onSkip} isDisabled={isLoading} className="min-h-12">
                                    Pular
                                </Button>
                            )}
                            <Button
                                type="button"
                                size="lg"
                                onClick={onNext}
                                isDisabled={!canNext}
                                isLoading={isLoading}
                                showTextWhileLoading
                                className="min-h-12 flex-1 sm:min-w-48 sm:flex-none"
                            >
                                {isLast ? finishLabel : nextLabel}
                            </Button>
                        </StepFooter>
                    )}
                </div>
                {aside && (
                    <aside className="hidden w-[420px] shrink-0 overflow-y-auto border-l border-secondary bg-secondary p-8 lg:block xl:w-[480px]">
                        {aside}
                    </aside>
                )}
            </div>
        </div>
    );
}

export interface StepHeaderProps {
    title: string;
    current: number;
    total: number;
    onClose: () => void;
    onBack?: () => void;
}

export function StepHeader({ title, current, total, onClose, onBack }: StepHeaderProps) {
    const pct = total > 0 ? ((current + 1) / total) * 100 : 0;
    return (
        <header className="shrink-0 border-b border-secondary bg-primary">
            <div className="flex h-14 items-center gap-2 px-2 sm:px-4">
                {onBack ? (
                    <button
                        type="button"
                        onClick={onBack}
                        aria-label="Voltar"
                        className="flex size-11 items-center justify-center rounded-lg text-fg-quaternary outline-focus-ring hover:bg-primary_hover focus-visible:outline-2"
                    >
                        <ArrowLeft className="size-5" />
                    </button>
                ) : (
                    <span className="size-11" />
                )}
                <h1 className="min-w-0 flex-1 truncate text-center text-md font-semibold text-primary">{title}</h1>
                <span className="w-14 shrink-0 text-right text-sm text-tertiary tabular-nums" aria-live="polite">
                    {current + 1} de {total}
                </span>
                <button
                    type="button"
                    onClick={onClose}
                    aria-label="Fechar"
                    className="flex size-11 items-center justify-center rounded-lg text-fg-quaternary outline-focus-ring hover:bg-primary_hover focus-visible:outline-2"
                >
                    <XClose className="size-5" />
                </button>
            </div>
            <div
                className="h-1 w-full bg-secondary"
                role="progressbar"
                aria-valuemin={0}
                aria-valuemax={total}
                aria-valuenow={current + 1}
                aria-label="Progresso"
            >
                <div className="h-full bg-brand-solid transition-[width] duration-300 motion-reduce:transition-none" style={{ width: `${pct}%` }} />
            </div>
        </header>
    );
}

/** Rodapé fixo do wizard: botões principais sempre visíveis, acima da safe-area do celular. */
export function StepFooter({ children, className }: { children: ReactNode; className?: string }) {
    return (
        <footer className={cx("sticky bottom-0 shrink-0 border-t border-secondary bg-primary px-4 pt-3 pb-safe lg:px-8", className)}>
            <div className="mx-auto flex w-full max-w-[560px] items-center justify-end gap-3 pb-3">{children}</div>
        </footer>
    );
}
