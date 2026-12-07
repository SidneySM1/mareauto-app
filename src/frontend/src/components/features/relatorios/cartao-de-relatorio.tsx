// Casca de um cartão de relatório (TELAS §3.24): título, descrição, "Exportar CSV" e os estados
// padrão de TELAS §0 (skeleton no formato real, erro com "Tentar de novo", vazio explicando).
//
// Existe para os nove cartões não repetirem nove vezes a mesma moldura — e, mais importante, para
// um cartão que FALHA não derrubar os outros oito: cada cartão tem o seu `useQuery` e o seu erro.
//
// Card de grade: `h-full` no container e `mt-auto` no rodapé (CONTEXTO §5.4).
import type { FC, ReactNode } from "react";
import { Download01 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { FeaturedIcon } from "@/components/foundations/featured-icon/featured-icon";
import { Skeleton } from "@/components/shared/skeleton-card";
import { cx } from "@/utils/cx";

export interface CartaoDeRelatorioProps {
    titulo: string;
    descricao?: string;
    icone?: FC<{ className?: string }>;
    isLoading?: boolean;
    error?: unknown;
    onRetry?: () => void;
    /** Verdadeiro quando a consulta respondeu sem nada no período. */
    vazio?: boolean;
    vazioTitulo?: string;
    vazioDescricao?: string;
    onExportar?: () => void;
    exportando?: boolean;
    /** Linha de números acima do conteúdo (ticket médio, totais…). */
    indicadores?: ReactNode;
    children?: ReactNode;
    className?: string;
}

export function CartaoDeRelatorio({
    titulo,
    descricao,
    icone: Icone,
    isLoading,
    error,
    onRetry,
    vazio,
    vazioTitulo = "Sem dados neste período",
    vazioDescricao = "Experimente um período maior.",
    onExportar,
    exportando,
    indicadores,
    children,
    className,
}: CartaoDeRelatorioProps) {
    return (
        <section
            className={cx("flex h-full flex-col rounded-xl bg-primary shadow-xs ring-1 ring-secondary ring-inset", className)}
            aria-busy={isLoading || undefined}
        >
            <header className="flex items-start justify-between gap-3 border-b border-secondary px-4 py-3">
                <div className="flex min-w-0 items-start gap-3">
                    {Icone && <FeaturedIcon icon={Icone} theme="modern" color="brand" size="sm" className="shrink-0 max-sm:hidden" />}
                    <div className="min-w-0">
                        <h2 className="text-md font-semibold text-primary">{titulo}</h2>
                        {descricao && <p className="text-sm text-tertiary">{descricao}</p>}
                    </div>
                </div>
            </header>

            {indicadores && !isLoading && !error && <div className="border-b border-secondary px-4 py-3">{indicadores}</div>}

            <div className="flex-1 px-4 py-4">
                {error ? (
                    <ErrorState compact error={error} onRetry={onRetry} />
                ) : isLoading ? (
                    // Esqueleto no FORMATO REAL (TELAS §0): barras de gráfico, não blocos genéricos.
                    <div className="flex h-40 items-end gap-2" role="status" aria-label="Carregando">
                        {[60, 85, 40, 95, 55, 70, 30].map((altura, i) => (
                            <Skeleton key={i} className="flex-1 rounded-t-md" style={{ height: `${altura}%` }} />
                        ))}
                        <span className="sr-only">Carregando…</span>
                    </div>
                ) : vazio ? (
                    <EmptyState compact title={vazioTitulo} description={vazioDescricao} illustration={false} />
                ) : (
                    children
                )}
            </div>

            {onExportar && !error && (
                <footer className="mt-auto border-t border-secondary px-4 py-3">
                    <Button color="link-color" size="md" iconLeading={Download01} onClick={onExportar} isLoading={exportando} className="min-h-11">
                        Exportar CSV
                    </Button>
                </footer>
            )}
        </section>
    );
}

/** Um número grande com rótulo, para a faixa de indicadores de um cartão. */
export function IndicadorDeRelatorio({ rotulo, valor, tom }: { rotulo: string; valor: string; tom?: "default" | "success" | "warning" | "error" }) {
    const cor =
        tom === "success"
            ? "text-success-primary"
            : tom === "warning"
              ? "text-warning-primary"
              : tom === "error"
                ? "text-error-primary"
                : "text-primary";
    return (
        <div className="min-w-0">
            <dt className="truncate text-xs text-tertiary">{rotulo}</dt>
            <dd className={cx("text-lg font-semibold tabular-nums", cor)}>{valor}</dd>
        </div>
    );
}

/** Faixa de indicadores: 2 colunas no celular, 4 no desktop. */
export function FaixaDeIndicadores({ children }: { children: ReactNode }) {
    return <dl className="grid grid-cols-2 gap-3 sm:grid-cols-4">{children}</dl>;
}
