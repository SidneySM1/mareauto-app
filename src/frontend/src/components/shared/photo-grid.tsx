// PhotoGrid {attachments, slots, onUpload(files, slot), onDelete, stage} (PLANO §3.23).
// Grade 2×3 no celular com slots-guia (Frente, Traseira, Lateral esq., Lateral dir., Painel com km) e
// um bloco "Mais fotos" (TELAS §3.5). Cada miniatura mostra o estado do upload: a OS é criada antes de
// as fotos terminarem de subir, então `Pending` é normal e `Failed` oferece "Tentar de novo".
import { type ReactNode, useMemo, useState } from "react";
import { AlertTriangle, Eye, EyeOff, Plus, RefreshCw02, Trash01 } from "@untitledui/icons";
import { CameraCapture } from "@/components/shared/camera-capture";
import { PhotoLightbox, type LightboxPhoto } from "@/components/shared/photo-lightbox";
import type { AttachmentStage, PhotoSlot, UploadStatus } from "@/lib/api/types";
import { ATTACHMENT_STAGE_LABELS, PHOTO_SLOT_LABELS } from "@/lib/labels/os";
import { cx } from "@/utils/cx";

/** Shape mínimo que a grade precisa — `AnexoOs` de `lib/api/os` encaixa por estrutura. */
export interface PhotoGridItem {
    id: string;
    url: string | null;
    thumbnailUrl?: string | null;
    slot?: PhotoSlot | null;
    stage?: AttachmentStage | null;
    legenda?: string | null;
    visivelCliente?: boolean;
    uploadStatus?: UploadStatus;
    /** 0–100 enquanto sobe (opcional; sem isso mostra só "enviando"). */
    progresso?: number;
}

export interface PhotoGridProps {
    attachments: PhotoGridItem[];
    /** Slots-guia na ordem desejada. Vazio = grade livre, sem guias. */
    slots?: PhotoSlot[];
    /** Etapa das fotos adicionadas aqui (vai no `Attachment.Stage`). */
    stage?: AttachmentStage;
    onUpload?: (files: File[], slot: PhotoSlot | null) => void;
    onDelete?: (item: PhotoGridItem) => void;
    onRetry?: (item: PhotoGridItem) => void;
    onCaptionChange?: (item: PhotoGridItem, legenda: string) => void;
    /** Com isto a miniatura ganha o olho "visível ao cliente" (aba Fotos do detalhe). */
    onVisibilityChange?: (item: PhotoGridItem, visivel: boolean) => void;
    /** Só leitura: sem câmera, sem excluir (impressão, página pública, papel sem permissão). */
    readOnly?: boolean;
    /** Texto quando não há nenhuma foto e a grade é só leitura. */
    emptyLabel?: string;
    footer?: ReactNode;
    className?: string;
}

export function PhotoGrid({
    attachments,
    slots = [],
    stage,
    onUpload,
    onDelete,
    onRetry,
    onCaptionChange,
    onVisibilityChange,
    readOnly,
    emptyLabel = "Nenhuma foto nesta etapa.",
    footer,
    className,
}: PhotoGridProps) {
    const [aberta, setAberta] = useState<number | null>(null);

    // Primeiro a foto de cada slot-guia, na ordem dos slots; depois as extras.
    const { porSlot, extras } = useMemo(() => {
        const mapa = new Map<PhotoSlot, PhotoGridItem>();
        const sobra: PhotoGridItem[] = [];
        for (const item of attachments) {
            if (item.slot && slots.includes(item.slot) && !mapa.has(item.slot)) mapa.set(item.slot, item);
            else sobra.push(item);
        }
        return { porSlot: mapa, extras: sobra };
    }, [attachments, slots]);

    const ordenadas = useMemo(
        () => [...slots.map((s) => porSlot.get(s)).filter((x): x is PhotoGridItem => !!x), ...extras],
        [slots, porSlot, extras],
    );

    const lightbox: LightboxPhoto[] = ordenadas.map((item) => ({
        id: item.id,
        url: item.url ?? item.thumbnailUrl ?? null,
        legenda: item.legenda ?? null,
        contexto: [item.stage ? ATTACHMENT_STAGE_LABELS[item.stage] : null, item.slot ? PHOTO_SLOT_LABELS[item.slot] : null].filter(Boolean).join(" · "),
    }));

    const abrir = (item: PhotoGridItem) => setAberta(ordenadas.findIndex((o) => o.id === item.id));

    if (readOnly && ordenadas.length === 0) return <p className={cx("text-sm text-tertiary", className)}>{emptyLabel}</p>;

    return (
        <div className={cx("flex flex-col gap-3", className)}>
            <div className="grid grid-cols-2 gap-2 sm:grid-cols-3">
                {slots.map((slot) => {
                    const item = porSlot.get(slot);
                    return (
                        <Celula key={slot} rotulo={PHOTO_SLOT_LABELS[slot]}>
                            {item ? (
                                <Miniatura
                                    item={item}
                                    onOpen={() => abrir(item)}
                                    onDelete={readOnly ? undefined : onDelete}
                                    onRetry={onRetry}
                                    onVisibilityChange={readOnly ? undefined : onVisibilityChange}
                                />
                            ) : readOnly ? (
                                <Vazio rotulo={PHOTO_SLOT_LABELS[slot]} />
                            ) : (
                                <CameraCapture
                                    multiple={false}
                                    iconOnly
                                    label={PHOTO_SLOT_LABELS[slot]}
                                    onCapture={(files) => onUpload?.(files, slot)}
                                    className="h-full min-h-20 rounded-lg"
                                />
                            )}
                        </Celula>
                    );
                })}

                {extras.map((item) => (
                    <Celula key={item.id} rotulo={item.slot ? PHOTO_SLOT_LABELS[item.slot] : (item.legenda ?? "Foto")}>
                        <Miniatura
                            item={item}
                            onOpen={() => abrir(item)}
                            onDelete={readOnly ? undefined : onDelete}
                            onRetry={onRetry}
                            onVisibilityChange={readOnly ? undefined : onVisibilityChange}
                        />
                    </Celula>
                ))}

                {!readOnly && (
                    <Celula rotulo="Mais fotos">
                        <CameraCapture
                            iconOnly
                            onCapture={(files) => onUpload?.(files, null)}
                            className="h-full min-h-20 rounded-lg"
                            label="Mais fotos"
                        />
                    </Celula>
                )}
            </div>

            {!readOnly && stage && (
                <p className="text-xs text-quaternary">
                    <Plus className="mr-1 inline size-3" aria-hidden="true" />
                    Fotos desta tela entram como {ATTACHMENT_STAGE_LABELS[stage].toLowerCase()}.
                </p>
            )}
            {footer}

            <PhotoLightbox
                photos={lightbox}
                index={aberta}
                onIndexChange={setAberta}
                onDelete={
                    readOnly || !onDelete
                        ? undefined
                        : (foto) => {
                              const item = ordenadas.find((o) => o.id === foto.id);
                              if (item) onDelete(item);
                              setAberta(null);
                          }
                }
                onCaptionChange={
                    readOnly || !onCaptionChange
                        ? undefined
                        : (foto, legenda) => {
                              const item = ordenadas.find((o) => o.id === foto.id);
                              if (item) onCaptionChange(item, legenda);
                          }
                }
            />
        </div>
    );
}

function Celula({ rotulo, children }: { rotulo: string; children: ReactNode }) {
    return (
        <div className="flex flex-col gap-1">
            <div className="relative aspect-4/3 overflow-hidden rounded-lg bg-secondary">{children}</div>
            <span className="truncate text-xs text-tertiary">{rotulo}</span>
        </div>
    );
}

function Vazio({ rotulo }: { rotulo: string }) {
    return (
        <div className="flex size-full items-center justify-center text-center text-xs text-quaternary">
            <span>Sem foto de {rotulo.toLowerCase()}</span>
        </div>
    );
}

function Miniatura({
    item,
    onOpen,
    onDelete,
    onRetry,
    onVisibilityChange,
}: {
    item: PhotoGridItem;
    onOpen: () => void;
    onDelete?: (item: PhotoGridItem) => void;
    onRetry?: (item: PhotoGridItem) => void;
    onVisibilityChange?: (item: PhotoGridItem, visivel: boolean) => void;
}) {
    const pendente = item.uploadStatus === "Pending";
    const falhou = item.uploadStatus === "Failed";
    const src = item.thumbnailUrl ?? item.url;

    return (
        <div className="group size-full">
            <button type="button" onClick={onOpen} className="size-full outline-focus-ring focus-visible:outline-2 focus-visible:-outline-offset-2">
                {src ? (
                    <img src={src} alt={item.legenda ?? "Foto do veículo"} loading="lazy" className={cx("size-full object-cover", pendente && "opacity-60")} />
                ) : (
                    <span className="flex size-full items-center justify-center text-xs text-quaternary">Enviando…</span>
                )}
            </button>

            {pendente && (
                <span className="absolute inset-x-1 bottom-1 h-1.5 overflow-hidden rounded-full bg-fg-white/40">
                    <span
                        className="block h-full rounded-full bg-brand-solid motion-safe:transition-[width]"
                        style={{ width: `${item.progresso ?? 35}%` }}
                    />
                </span>
            )}

            {falhou && (
                <button
                    type="button"
                    onClick={() => onRetry?.(item)}
                    className="absolute inset-0 flex flex-col items-center justify-center gap-1 bg-error-solid/85 text-xs font-semibold text-fg-white"
                >
                    <AlertTriangle className="size-4" />
                    Falhou
                    {onRetry && (
                        <span className="flex items-center gap-1 underline">
                            <RefreshCw02 className="size-3" />
                            Tentar de novo
                        </span>
                    )}
                </button>
            )}

            {/* Ações sempre visíveis (nada depende de hover — TELAS §0). */}
            <div className="absolute top-1 right-1 flex gap-1">
                {onVisibilityChange && (
                    <AcaoMiniatura
                        label={item.visivelCliente ? "Esconder do cliente" : "Mostrar ao cliente"}
                        onClick={() => onVisibilityChange(item, !item.visivelCliente)}
                    >
                        {item.visivelCliente ? <Eye className="size-4" /> : <EyeOff className="size-4" />}
                    </AcaoMiniatura>
                )}
                {onDelete && (
                    <AcaoMiniatura label="Excluir foto" onClick={() => onDelete(item)}>
                        <Trash01 className="size-4" />
                    </AcaoMiniatura>
                )}
            </div>
        </div>
    );
}

function AcaoMiniatura({ label, onClick, children }: { label: string; onClick: () => void; children: ReactNode }) {
    return (
        <button
            type="button"
            aria-label={label}
            title={label}
            onClick={onClick}
            className="flex size-8 items-center justify-center rounded-md bg-overlay/70 text-fg-white outline-focus-ring hover:bg-overlay focus-visible:outline-2"
        >
            {children}
        </button>
    );
}
