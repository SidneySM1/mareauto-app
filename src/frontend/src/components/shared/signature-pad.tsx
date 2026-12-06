// SignaturePad {onChange(dataUrl|null), fullscreen} (PLANO §3.23) — assinatura do cliente no check-in,
// na aprovação de balcão e na entrega. Canvas com Pointer Events (serve dedo, caneta e mouse),
// `touch-none` para o navegador não rolar a página durante o traço.
// Devolve `data:image/png;base64,…`, que é o formato que a API espera em `assinaturaBase64`.
import { type ReactNode, useCallback, useEffect, useRef, useState } from "react";
import { Eraser, Maximize01 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { cx } from "@/utils/cx";

export interface SignaturePadProps {
    /** `null` quando o traço é apagado. */
    onChange: (dataUrl: string | null) => void;
    /** Área alta, sugerindo virar o aparelho (assinatura em paisagem). */
    fullscreen?: boolean;
    label?: string;
    hint?: ReactNode;
    isDisabled?: boolean;
    className?: string;
}

export function SignaturePad({ onChange, fullscreen, label = "Assinatura", hint, isDisabled, className }: SignaturePadProps) {
    const canvasRef = useRef<HTMLCanvasElement>(null);
    const desenhando = useRef(false);
    const [temTraco, setTemTraco] = useState(false);
    const [retrato, setRetrato] = useState(false);

    // Canvas em pixels reais do aparelho: sem isto o traço sai borrado no celular.
    const ajustar = useCallback(() => {
        const canvas = canvasRef.current;
        if (!canvas) return;
        const rect = canvas.getBoundingClientRect();
        const escala = window.devicePixelRatio || 1;
        // Só redimensiona quando muda de verdade (redimensionar limpa o canvas).
        if (canvas.width === Math.round(rect.width * escala) && canvas.height === Math.round(rect.height * escala)) return;
        canvas.width = Math.round(rect.width * escala);
        canvas.height = Math.round(rect.height * escala);
        const ctx = canvas.getContext("2d");
        if (!ctx) return;
        ctx.scale(escala, escala);
        ctx.lineWidth = 2.2;
        ctx.lineCap = "round";
        ctx.lineJoin = "round";
        // Preto fixo (não token): a assinatura é documento e vai para a impressão em papel branco.
        ctx.strokeStyle = "#101828";
    }, []);

    useEffect(() => {
        ajustar();
        const onResize = () => {
            ajustar();
            setRetrato(window.innerHeight > window.innerWidth);
        };
        setRetrato(window.innerHeight > window.innerWidth);
        window.addEventListener("resize", onResize);
        return () => window.removeEventListener("resize", onResize);
    }, [ajustar]);

    function ponto(e: React.PointerEvent<HTMLCanvasElement>) {
        const rect = e.currentTarget.getBoundingClientRect();
        return { x: e.clientX - rect.left, y: e.clientY - rect.top };
    }

    function comecar(e: React.PointerEvent<HTMLCanvasElement>) {
        if (isDisabled) return;
        const ctx = canvasRef.current?.getContext("2d");
        if (!ctx) return;
        e.currentTarget.setPointerCapture(e.pointerId);
        desenhando.current = true;
        const { x, y } = ponto(e);
        ctx.beginPath();
        ctx.moveTo(x, y);
    }

    function mover(e: React.PointerEvent<HTMLCanvasElement>) {
        if (!desenhando.current) return;
        const ctx = canvasRef.current?.getContext("2d");
        if (!ctx) return;
        const { x, y } = ponto(e);
        ctx.lineTo(x, y);
        ctx.stroke();
        if (!temTraco) setTemTraco(true);
    }

    function terminar() {
        if (!desenhando.current) return;
        desenhando.current = false;
        const canvas = canvasRef.current;
        if (!canvas) return;
        onChange(canvas.toDataURL("image/png"));
    }

    function limpar() {
        const canvas = canvasRef.current;
        const ctx = canvas?.getContext("2d");
        if (!canvas || !ctx) return;
        ctx.clearRect(0, 0, canvas.width, canvas.height);
        setTemTraco(false);
        onChange(null);
    }

    return (
        <div className={cx("flex flex-col gap-2", className)}>
            <div className="flex items-center justify-between gap-2">
                <span className="text-sm font-medium text-secondary">{label}</span>
                {temTraco && (
                    <Button size="sm" color="link-gray" iconLeading={Eraser} className="min-h-11" onClick={limpar} isDisabled={isDisabled}>
                        Apagar
                    </Button>
                )}
            </div>

            <div className={cx("relative rounded-xl bg-primary ring-1 ring-secondary ring-inset", isDisabled && "opacity-60")}>
                <canvas
                    ref={canvasRef}
                    onPointerDown={comecar}
                    onPointerMove={mover}
                    onPointerUp={terminar}
                    onPointerCancel={terminar}
                    aria-label={label}
                    className={cx("block w-full touch-none rounded-xl", fullscreen ? "h-64 sm:h-80" : "h-40")}
                />
                {!temTraco && (
                    <span className="pointer-events-none absolute inset-0 flex items-center justify-center text-sm text-placeholder">
                        Assine com o dedo
                    </span>
                )}
                {/* Linha de base, como no papel. */}
                <span aria-hidden="true" className="pointer-events-none absolute inset-x-6 bottom-6 border-b border-dashed border-secondary" />
            </div>

            {fullscreen && retrato && (
                <p className="flex items-center gap-2 text-xs text-tertiary">
                    <Maximize01 className="size-3.5 shrink-0" />
                    Vire o aparelho na horizontal: a assinatura fica melhor.
                </p>
            )}
            {hint && <p className="text-xs text-tertiary">{hint}</p>}
        </div>
    );
}
