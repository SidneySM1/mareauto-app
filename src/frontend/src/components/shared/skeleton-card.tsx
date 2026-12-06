// Esqueleto no formato real do conteúdo (TELAS §0). O shimmer (animate-pulse) desliga em prefers-reduced-motion.
import type { HTMLAttributes } from "react";
import { cx } from "@/utils/cx";

/** Bloco cinza base: `<Skeleton className="h-4 w-32" />`. */
export function Skeleton({ className, ...props }: HTMLAttributes<HTMLDivElement>) {
    return <div aria-hidden="true" className={cx("animate-pulse rounded-md bg-tertiary motion-reduce:animate-none", className)} {...props} />;
}

export interface SkeletonCardProps {
    /** Linhas de texto (padrão 3). */
    lines?: number;
    /** Imagem/avatar: "top" (banner), "left" (thumb quadrada) ou false. */
    media?: "top" | "left" | false;
    /** Quantidade de chips abaixo do texto. */
    chips?: number;
    /** Quantidade de botões no rodapé. */
    buttons?: number;
    className?: string;
}

export function SkeletonCard({ lines = 3, media = false, chips = 0, buttons = 0, className }: SkeletonCardProps) {
    const widths = ["w-3/4", "w-full", "w-5/6", "w-2/3", "w-1/2"];
    return (
        <div
            role="status"
            aria-busy="true"
            aria-label="Carregando"
            className={cx("flex flex-col gap-4 rounded-xl bg-primary p-4 shadow-xs ring-1 ring-secondary ring-inset", className)}
        >
            {media === "top" && <Skeleton className="aspect-video w-full rounded-lg" />}
            <div className={cx("flex gap-3", media === "left" && "items-start")}>
                {media === "left" && <Skeleton className="size-14 shrink-0 rounded-lg" />}
                <div className="flex min-w-0 flex-1 flex-col gap-2.5">
                    <Skeleton className="h-4 w-1/3" />
                    {Array.from({ length: lines }, (_, i) => (
                        <Skeleton key={i} className={cx("h-3", widths[i % widths.length])} />
                    ))}
                </div>
            </div>
            {chips > 0 && (
                <div className="flex gap-2">
                    {Array.from({ length: chips }, (_, i) => (
                        <Skeleton key={i} className="h-6 w-20 rounded-full" />
                    ))}
                </div>
            )}
            {buttons > 0 && (
                <div className="flex gap-3">
                    {Array.from({ length: buttons }, (_, i) => (
                        <Skeleton key={i} className={cx("h-11 rounded-lg", i === 0 ? "flex-1" : "w-24")} />
                    ))}
                </div>
            )}
            <span className="sr-only">Carregando…</span>
        </div>
    );
}
