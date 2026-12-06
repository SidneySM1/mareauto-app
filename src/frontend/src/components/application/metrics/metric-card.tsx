// Card de métrica das telas do painel (Início, Relatórios…): ícone, rótulo e valor.
import type { FC } from "react";
import { FeaturedIcon } from "@/components/foundations/featured-icon/featured-icon";

interface MetricCardProps {
    icon: FC<{ className?: string }>;
    label: string;
    value: string;
    /** Texto pequeno abaixo do valor (ex.: variação ou contexto). */
    hint?: string;
}

/** Fileira de cards: no celular vira um trilho de rolagem horizontal (um card e a ponta do próximo, com encaixe ao
 *  soltar) em vez de empilhar; do `sm` para cima é a grade de sempre. Some a classe das colunas, ex.: "sm:grid-cols-3".
 *  O -mx-4/px-4 leva o trilho até a borda da tela e conta com o px-4 da página. */
export const CARD_RAIL =
    "max-sm:-mx-4 max-sm:flex max-sm:snap-x max-sm:snap-mandatory max-sm:scroll-px-4 max-sm:overflow-x-auto max-sm:px-4 max-sm:pb-1 max-sm:scrollbar-hide! max-sm:*:w-[72%] max-sm:*:shrink-0 max-sm:*:snap-start sm:grid";

export function MetricCard({ icon, label, value, hint }: MetricCardProps) {
    // Celular: ícone ao lado do texto e valor menor, para o card ficar baixo. Do `sm` para cima, ícone em cima.
    return (
        <div className="flex items-center gap-3 rounded-xl bg-primary p-4 shadow-xs ring-1 ring-secondary ring-inset sm:flex-col sm:items-stretch sm:gap-0 sm:p-5">
            <div className="flex shrink-0 items-start justify-between gap-2">
                <FeaturedIcon icon={icon} theme="modern" color="brand" size="lg" className="max-sm:size-10" />
            </div>
            <div className="min-w-0">
                <p className="text-sm text-tertiary sm:mt-5">{label}</p>
                <p className="text-xl font-semibold text-primary sm:mt-1 sm:text-display-sm">{value}</p>
                {hint && <p className="mt-0.5 text-xs text-tertiary">{hint}</p>}
            </div>
        </div>
    );
}
