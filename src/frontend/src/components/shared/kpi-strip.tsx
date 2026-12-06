// Faixa de KPIs (TELAS §3.2, §3.20): cards de métrica; no celular vira carrossel horizontal com 2 por tela.
import type { FC } from "react";
import { ArrowRight } from "@untitledui/icons";
import { Link } from "react-router";
import { FeaturedIcon } from "@/components/foundations/featured-icon/featured-icon";
import { Skeleton } from "@/components/shared/skeleton-card";
import { cx } from "@/utils/cx";

export interface KpiItem {
    key: string;
    label: string;
    value: string | number;
    /** Linha pequena abaixo do valor (ex.: "+3 hoje"). */
    hint?: string;
    icon?: FC<{ className?: string }>;
    /** Cor do ícone/valor conforme a situação. */
    tone?: "default" | "brand" | "success" | "warning" | "error";
    /** Deep link ao clicar no card. */
    href?: string;
    onClick?: () => void;
}

export interface KpiStripProps {
    items: KpiItem[];
    isLoading?: boolean;
    /** Colunas a partir de `sm` (padrão: tantas quanto itens, até 5). */
    columns?: 2 | 3 | 4 | 5;
    className?: string;
}

const TONE_TEXT: Record<NonNullable<KpiItem["tone"]>, string> = {
    default: "text-primary",
    brand: "text-brand-secondary",
    success: "text-success-primary",
    warning: "text-warning-primary",
    error: "text-error-primary",
};

const TONE_ICON: Record<NonNullable<KpiItem["tone"]>, "gray" | "brand" | "success" | "warning" | "error"> = {
    default: "gray",
    brand: "brand",
    success: "success",
    warning: "warning",
    error: "error",
};

const COLS: Record<2 | 3 | 4 | 5, string> = {
    2: "sm:grid-cols-2",
    3: "sm:grid-cols-3",
    4: "sm:grid-cols-2 lg:grid-cols-4",
    5: "sm:grid-cols-3 lg:grid-cols-5",
};

/** Trilho no celular: 2 cards por tela com encaixe; grade a partir de `sm`. */
const RAIL =
    "max-sm:-mx-4 max-sm:flex max-sm:snap-x max-sm:snap-mandatory max-sm:scroll-px-4 max-sm:overflow-x-auto max-sm:px-4 max-sm:pb-1 max-sm:scrollbar-hide! max-sm:*:w-[46%] max-sm:*:shrink-0 max-sm:*:snap-start sm:grid sm:gap-4";

export function KpiStrip({ items, isLoading, columns, className }: KpiStripProps) {
    const cols = columns ?? (Math.min(Math.max(items.length, 2), 5) as 2 | 3 | 4 | 5);

    return (
        <div className={cx(RAIL, "gap-3", COLS[cols], className)}>
            {isLoading && items.length === 0
                ? Array.from({ length: cols }, (_, i) => (
                      <div key={i} className="flex flex-col gap-3 rounded-xl bg-primary p-4 shadow-xs ring-1 ring-secondary ring-inset">
                          <Skeleton className="h-3 w-2/3" />
                          <Skeleton className="h-7 w-1/2" />
                      </div>
                  ))
                : items.map((item) => <KpiCard key={item.key} item={item} isLoading={isLoading} />)}
        </div>
    );
}

function KpiCard({ item, isLoading }: { item: KpiItem; isLoading?: boolean }) {
    const tone = item.tone ?? "default";
    const Icon = item.icon;
    const interactive = !!item.href || !!item.onClick;

    const body = (
        <>
            <div className="flex items-start justify-between gap-2">
                {Icon ? <FeaturedIcon icon={Icon} theme="modern" color={TONE_ICON[tone]} size="md" /> : <span />}
                {interactive && <ArrowRight className="size-4 text-fg-quaternary" aria-hidden="true" />}
            </div>
            <div className="mt-3 min-w-0">
                <p className="truncate text-sm text-tertiary">{item.label}</p>
                {isLoading ? (
                    <Skeleton className="mt-1 h-7 w-1/2" />
                ) : (
                    <p className={cx("mt-0.5 text-display-xs font-semibold tabular-nums", TONE_TEXT[tone])}>{item.value}</p>
                )}
                {item.hint && <p className="mt-0.5 truncate text-xs text-tertiary">{item.hint}</p>}
            </div>
        </>
    );

    const className = cx(
        "flex flex-col rounded-xl bg-primary p-4 text-left shadow-xs ring-1 ring-secondary ring-inset",
        interactive && "cursor-pointer outline-focus-ring transition hover:bg-primary_hover focus-visible:outline-2 focus-visible:outline-offset-2",
    );

    if (item.href) {
        return (
            <Link to={item.href} className={className} aria-label={`${item.label}: ${item.value}`}>
                {body}
            </Link>
        );
    }
    if (item.onClick) {
        return (
            <button type="button" onClick={item.onClick} className={className} aria-label={`${item.label}: ${item.value}`}>
                {body}
            </button>
        );
    }
    return <div className={className}>{body}</div>;
}
