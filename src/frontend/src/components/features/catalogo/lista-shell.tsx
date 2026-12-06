// Moldura das quatro abas de /catalogo (TELAS §3.18): busca, filtros, botão de criar, estados padrão
// (skeleton, erro, vazio, "nada com estes filtros") e paginação. Mantém as abas curtas e iguais entre si.
import type { ReactNode } from "react";
import { Plus, SearchLg } from "@untitledui/icons";
import { Input as AriaInput, Group as AriaGroup, Label as AriaLabel, TextField as AriaTextField } from "react-aria-components";
import { PaginationCardDefault } from "@/components/application/pagination/pagination";
import { Button } from "@/components/base/buttons/button";
import { EmptyState, NoResults } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { cx } from "@/utils/cx";

export interface ListaShellProps {
    /** Rótulo do campo de busca (leitor de tela) e placeholder. */
    buscaLabel: string;
    buscaPlaceholder: string;
    busca: string;
    onBusca: (valor: string) => void;
    /** Selects/toggles de filtro à direita da busca. */
    filtros?: ReactNode;
    /** Rótulo do botão primário; sem `onCriar` o botão não aparece (sem permissão de editar). */
    criarLabel?: string;
    onCriar?: () => void;
    /** Ações secundárias (Restaurar padrão, Reajuste). */
    acoes?: ReactNode;
    isLoading: boolean;
    isError: boolean;
    onTentarDeNovo: () => void;
    /** Nenhum registro no total (não é filtro). */
    vazio: boolean;
    vazioTitulo: string;
    vazioDescricao: string;
    /** Nenhum resultado para o filtro atual. */
    semResultado: boolean;
    onLimparFiltros: () => void;
    page: number;
    totalPaginas: number;
    onPage: (page: number) => void;
    children: ReactNode;
}

export function ListaShell({
    buscaLabel,
    buscaPlaceholder,
    busca,
    onBusca,
    filtros,
    criarLabel,
    onCriar,
    acoes,
    isLoading,
    isError,
    onTentarDeNovo,
    vazio,
    vazioTitulo,
    vazioDescricao,
    semResultado,
    onLimparFiltros,
    page,
    totalPaginas,
    onPage,
    children,
}: ListaShellProps) {
    return (
        <div className="flex flex-col gap-4">
            <div className="flex flex-col gap-3 lg:flex-row lg:items-center lg:justify-between">
                <AriaTextField value={busca} onChange={onBusca} className="flex w-full flex-col gap-1.5 lg:max-w-96">
                    <AriaLabel className="sr-only">{buscaLabel}</AriaLabel>
                    <AriaGroup
                        className={({ isFocusWithin }) =>
                            cx(
                                "flex h-11 items-center gap-2 rounded-lg bg-primary px-3 shadow-xs ring-1 ring-primary transition ring-inset",
                                isFocusWithin && "ring-2 ring-brand",
                            )
                        }
                    >
                        <SearchLg className="size-4 shrink-0 text-fg-quaternary" aria-hidden="true" />
                        <AriaInput
                            placeholder={buscaPlaceholder}
                            className="min-w-0 flex-1 bg-transparent text-md text-primary outline-hidden placeholder:text-placeholder"
                        />
                    </AriaGroup>
                </AriaTextField>

                <div className="flex flex-wrap items-center gap-2">
                    {filtros}
                    {acoes}
                    {onCriar && criarLabel && (
                        <Button size="md" iconLeading={Plus} onClick={onCriar} className="min-h-11">
                            {criarLabel}
                        </Button>
                    )}
                </div>
            </div>

            {isError ? (
                <ErrorState onRetry={onTentarDeNovo} />
            ) : isLoading ? (
                <SkeletonList count={5} variant="row" />
            ) : vazio ? (
                <EmptyState
                    title={vazioTitulo}
                    description={vazioDescricao}
                    action={onCriar && criarLabel ? { label: criarLabel, onClick: onCriar, icon: Plus } : undefined}
                />
            ) : semResultado ? (
                <NoResults onClear={onLimparFiltros} />
            ) : (
                <>
                    {children}
                    {totalPaginas > 1 && (
                        <PaginationCardDefault page={page} total={totalPaginas} onPageChange={onPage} />
                    )}
                </>
            )}
        </div>
    );
}
