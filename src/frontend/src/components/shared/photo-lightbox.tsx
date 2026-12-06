// PhotoLightbox — foto em tela cheia com navegação, girar, legenda e excluir (TELAS §3.5/§3.6).
// Modal nativo do react-aria para prender o foco; ← → navegam, Esc fecha. Girar é só visual (CSS):
// quem grava a rotação é o backend se um dia precisar — aqui serve para o recepcionista conferir.
import { type ReactNode, useEffect, useState } from "react";
import { ChevronLeft, ChevronRight, RefreshCw02, Trash01, XClose } from "@untitledui/icons";
import { Dialog as AriaDialog, Modal as AriaModal, ModalOverlay as AriaModalOverlay } from "react-aria-components";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { cx } from "@/utils/cx";

export interface LightboxPhoto {
    id: string;
    url: string | null;
    legenda?: string | null;
    /** Texto discreto acima da imagem (etapa, slot, data). */
    contexto?: string | null;
}

export interface PhotoLightboxProps {
    photos: LightboxPhoto[];
    /** Índice aberto; `null` fecha. */
    index: number | null;
    onIndexChange: (index: number | null) => void;
    onDelete?: (photo: LightboxPhoto) => void;
    /** Com `onCaptionChange` a legenda fica editável. */
    onCaptionChange?: (photo: LightboxPhoto, legenda: string) => void;
    footer?: ReactNode;
}

export function PhotoLightbox({ photos, index, onIndexChange, onDelete, onCaptionChange, footer }: PhotoLightboxProps) {
    const aberto = index !== null && index >= 0 && index < photos.length;
    const foto = aberto ? photos[index] : null;
    const [giro, setGiro] = useState(0);
    const [legenda, setLegenda] = useState("");

    // Troca de foto zera o giro e recarrega a legenda do item.
    useEffect(() => {
        setGiro(0);
        setLegenda(foto?.legenda ?? "");
    }, [foto?.id, foto?.legenda]);

    useEffect(() => {
        if (!aberto) return;
        function tecla(e: KeyboardEvent) {
            if (e.key === "ArrowLeft") onIndexChange(Math.max(0, (index ?? 0) - 1));
            if (e.key === "ArrowRight") onIndexChange(Math.min(photos.length - 1, (index ?? 0) + 1));
        }
        window.addEventListener("keydown", tecla);
        return () => window.removeEventListener("keydown", tecla);
    }, [aberto, index, photos.length, onIndexChange]);

    return (
        <AriaModalOverlay
            isOpen={aberto}
            onOpenChange={(open) => !open && onIndexChange(null)}
            isDismissable
            className="fixed inset-0 z-70 flex items-center justify-center bg-overlay/90 p-0 backdrop-blur-sm sm:p-6"
        >
            <AriaModal className="h-dvh w-full max-w-5xl outline-hidden sm:h-auto">
                <AriaDialog className="flex h-full flex-col outline-hidden" aria-label="Foto da ordem de serviço">
                    <div className="flex items-center justify-between gap-2 px-3 py-2 text-fg-white">
                        <span className="truncate text-sm">
                            {foto?.contexto}
                            {photos.length > 1 && (
                                <span className="ml-2 tabular-nums opacity-70">
                                    {(index ?? 0) + 1} de {photos.length}
                                </span>
                            )}
                        </span>
                        <div className="flex items-center gap-1">
                            <BotaoIcone label="Girar" onClick={() => setGiro((g) => (g + 90) % 360)}>
                                <RefreshCw02 className="size-5" />
                            </BotaoIcone>
                            {onDelete && foto && (
                                <BotaoIcone label="Excluir foto" onClick={() => onDelete(foto)}>
                                    <Trash01 className="size-5" />
                                </BotaoIcone>
                            )}
                            <BotaoIcone label="Fechar" onClick={() => onIndexChange(null)}>
                                <XClose className="size-5" />
                            </BotaoIcone>
                        </div>
                    </div>

                    <div className="relative flex min-h-0 flex-1 items-center justify-center">
                        {photos.length > 1 && (
                            <BotaoNavegar
                                lado="esq"
                                isDisabled={(index ?? 0) === 0}
                                onClick={() => onIndexChange(Math.max(0, (index ?? 0) - 1))}
                            />
                        )}
                        {foto?.url ? (
                            <img
                                src={foto.url}
                                alt={foto.legenda ?? "Foto do veículo"}
                                // `motion-safe` respeita prefers-reduced-motion (TELAS §0).
                                className="max-h-full max-w-full object-contain motion-safe:transition-transform"
                                style={{ transform: `rotate(${giro}deg)` }}
                            />
                        ) : (
                            <p className="text-sm text-fg-white/80">Esta foto ainda está subindo.</p>
                        )}
                        {photos.length > 1 && (
                            <BotaoNavegar
                                lado="dir"
                                isDisabled={(index ?? 0) === photos.length - 1}
                                onClick={() => onIndexChange(Math.min(photos.length - 1, (index ?? 0) + 1))}
                            />
                        )}
                    </div>

                    <div className="flex flex-col gap-2 bg-primary px-4 py-3 pb-[max(0.75rem,env(safe-area-inset-bottom))] sm:rounded-b-xl">
                        {onCaptionChange && foto ? (
                            <div className="flex items-end gap-2">
                                <Input
                                    label="Legenda"
                                    size="md"
                                    value={legenda}
                                    maxLength={200}
                                    placeholder="Ex.: risco no para-choque, já existia"
                                    onChange={(v: string) => setLegenda(v)}
                                    className="flex-1"
                                />
                                <Button size="lg" color="secondary" className="min-h-11" onClick={() => onCaptionChange(foto, legenda)}>
                                    Salvar
                                </Button>
                            </div>
                        ) : (
                            foto?.legenda && <p className="text-sm text-secondary">{foto.legenda}</p>
                        )}
                        {footer}
                    </div>
                </AriaDialog>
            </AriaModal>
        </AriaModalOverlay>
    );
}

function BotaoIcone({ label, onClick, children }: { label: string; onClick: () => void; children: ReactNode }) {
    return (
        <button
            type="button"
            aria-label={label}
            onClick={onClick}
            className="flex size-11 items-center justify-center rounded-lg text-fg-white outline-focus-ring hover:bg-fg-white/10 focus-visible:outline-2"
        >
            {children}
        </button>
    );
}

function BotaoNavegar({ lado, isDisabled, onClick }: { lado: "esq" | "dir"; isDisabled: boolean; onClick: () => void }) {
    return (
        <button
            type="button"
            aria-label={lado === "esq" ? "Foto anterior" : "Próxima foto"}
            disabled={isDisabled}
            onClick={onClick}
            className={cx(
                "absolute top-1/2 z-10 flex size-11 -translate-y-1/2 items-center justify-center rounded-full bg-fg-white/15 text-fg-white",
                "outline-focus-ring hover:bg-fg-white/25 focus-visible:outline-2 disabled:opacity-30",
                lado === "esq" ? "left-2" : "right-2",
            )}
        >
            {lado === "esq" ? <ChevronLeft className="size-6" /> : <ChevronRight className="size-6" />}
        </button>
    );
}
