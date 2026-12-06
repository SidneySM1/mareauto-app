// Lista de esqueletos no formato real: cards (mobile), linhas de tabela ou linhas simples de texto.
import { Skeleton, SkeletonCard, type SkeletonCardProps } from "@/components/shared/skeleton-card";
import { cx } from "@/utils/cx";

export interface SkeletonListProps {
    /** Quantidade de itens (padrão 3). */
    count?: number;
    /** "card" (padrão), "row" (linhas de tabela com 4 colunas) ou "line" (linhas de texto, ex.: busca). */
    variant?: "card" | "row" | "line";
    /** Props repassadas a cada SkeletonCard quando `variant="card"`. */
    card?: Omit<SkeletonCardProps, "className">;
    /** Colunas da grade para cards (ex.: "lg:grid-cols-2"). */
    className?: string;
}

export function SkeletonList({ count = 3, variant = "card", card, className }: SkeletonListProps) {
    const items = Array.from({ length: count }, (_, i) => i);

    if (variant === "row") {
        return (
            <div
                role="status"
                aria-busy="true"
                aria-label="Carregando"
                className={cx("overflow-hidden rounded-xl bg-primary shadow-xs ring-1 ring-secondary ring-inset", className)}
            >
                {items.map((i) => (
                    <div key={i} className="flex items-center gap-4 border-b border-secondary px-4 py-3.5 last:border-b-0">
                        <Skeleton className="h-4 w-16" />
                        <Skeleton className="h-4 flex-1" />
                        <Skeleton className="hidden h-4 w-28 sm:block" />
                        <Skeleton className="h-6 w-20 rounded-full" />
                    </div>
                ))}
            </div>
        );
    }

    if (variant === "line") {
        return (
            <div role="status" aria-busy="true" aria-label="Carregando" className={cx("flex flex-col gap-3", className)}>
                {items.map((i) => (
                    <div key={i} className="flex items-center gap-3">
                        <Skeleton className="size-9 shrink-0 rounded-lg" />
                        <div className="flex flex-1 flex-col gap-1.5">
                            <Skeleton className="h-3.5 w-2/3" />
                            <Skeleton className="h-3 w-1/3" />
                        </div>
                    </div>
                ))}
            </div>
        );
    }

    return (
        <div className={cx("grid gap-3", className)}>
            {items.map((i) => (
                <SkeletonCard key={i} {...card} />
            ))}
        </div>
    );
}
