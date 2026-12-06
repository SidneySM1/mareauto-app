// CameraCapture — botão único que abre a câmera traseira no celular (`capture="environment"`) e a
// galeria/arquivos no desktop. Comprime no cliente ANTES de subir (TELAS §3.5: ≤ 1600 px, ~0,4 MB),
// porque o sinal do pátio é ruim e a OS não espera o upload terminar.
// Alvo ≥ 56 px: é o botão que o mecânico aperta com a mão suja.
import { type ReactNode, useId, useRef, useState } from "react";
import { Camera01, Image03 } from "@untitledui/icons";
import { cx } from "@/utils/cx";

export interface CameraCaptureProps {
    /** Recebe os arquivos já comprimidos, na ordem em que foram escolhidos. */
    onCapture: (files: File[]) => void;
    multiple?: boolean;
    /** `environment` = câmera traseira (padrão); `false` deixa o sistema escolher (galeria no desktop). */
    capture?: "environment" | "user" | false;
    label?: ReactNode;
    /** Sem rótulo visível: só o ícone (usado dentro dos slots do PhotoGrid). */
    iconOnly?: boolean;
    isDisabled?: boolean;
    /** Lado maior em pixels depois da compressão. */
    maxSize?: number;
    /** Qualidade do JPEG (0–1). */
    quality?: number;
    /** Desliga a compressão (documentos, PDFs). */
    raw?: boolean;
    accept?: string;
    className?: string;
}

/**
 * Reduz a imagem para caber em `maxSize` no lado maior e devolve JPEG. Qualquer falha (HEIC que o
 * navegador não decodifica, canvas bloqueado) devolve o arquivo original: subir grande é melhor que
 * não subir.
 */
export async function compressImage(file: File, maxSize = 1600, quality = 0.72): Promise<File> {
    if (!file.type.startsWith("image/") || file.type === "image/gif") return file;
    try {
        const bitmap = await createImageBitmap(file);
        const escala = Math.min(1, maxSize / Math.max(bitmap.width, bitmap.height));
        // Já é pequena e leve: não recodifica (evita perder qualidade sem ganhar nada).
        if (escala === 1 && file.size <= 400_000) {
            bitmap.close?.();
            return file;
        }
        const canvas = document.createElement("canvas");
        canvas.width = Math.round(bitmap.width * escala);
        canvas.height = Math.round(bitmap.height * escala);
        const ctx = canvas.getContext("2d");
        if (!ctx) return file;
        ctx.drawImage(bitmap, 0, 0, canvas.width, canvas.height);
        bitmap.close?.();
        const blob = await new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, "image/jpeg", quality));
        if (!blob || blob.size >= file.size) return file;
        const nome = file.name.replace(/\.[^.]+$/, "") || "foto";
        return new File([blob], `${nome}.jpg`, { type: "image/jpeg", lastModified: Date.now() });
    } catch {
        return file;
    }
}

export function CameraCapture({
    onCapture,
    multiple = true,
    capture = "environment",
    label = "Tirar foto",
    iconOnly,
    isDisabled,
    maxSize = 1600,
    quality = 0.72,
    raw,
    accept = "image/*",
    className,
}: CameraCaptureProps) {
    const inputId = useId();
    const inputRef = useRef<HTMLInputElement>(null);
    const [processando, setProcessando] = useState(false);

    async function escolher(lista: FileList | null) {
        if (!lista?.length) return;
        const arquivos = Array.from(lista);
        setProcessando(true);
        try {
            const prontos = raw ? arquivos : await Promise.all(arquivos.map((f) => compressImage(f, maxSize, quality)));
            onCapture(prontos);
        } finally {
            setProcessando(false);
            // Limpa para a mesma foto poder ser escolhida de novo.
            if (inputRef.current) inputRef.current.value = "";
        }
    }

    return (
        <>
            <input
                ref={inputRef}
                id={inputId}
                type="file"
                accept={accept}
                multiple={multiple}
                {...(capture ? { capture } : {})}
                className="sr-only"
                disabled={isDisabled || processando}
                onChange={(e) => void escolher(e.target.files)}
            />
            <label
                htmlFor={inputId}
                className={cx(
                    "flex cursor-pointer items-center justify-center gap-2 rounded-lg border border-dashed border-brand text-sm font-semibold text-brand-secondary",
                    "min-h-14 px-4 transition hover:bg-brand-primary focus-within:outline-2 focus-within:outline-offset-2 focus-within:outline-focus-ring",
                    iconOnly && "min-h-14 w-full px-0",
                    (isDisabled || processando) && "pointer-events-none opacity-50",
                    className,
                )}
            >
                {capture === "environment" ? <Camera01 className="size-5 shrink-0" /> : <Image03 className="size-5 shrink-0" />}
                {!iconOnly && <span>{processando ? "Preparando…" : label}</span>}
            </label>
        </>
    );
}
