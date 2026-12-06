// Paginação no rodapé de tabelas (PaginationCardAdvanced da Untitled UI):
// "Página [n] de N" à esquerda; primeira/anterior, números e próxima/última à direita.
// Itens por página ficam nos filtros da tela, então o seletor de linhas da Untitled não entra aqui.
import { type KeyboardEvent, useEffect, useState } from "react";
import { ArrowLeft, ArrowRight, ChevronLeft, ChevronLeftDouble, ChevronRight, ChevronRightDouble } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { InputBase } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { cx } from "@/utils/cx";
import { Pagination } from "./pagination-base";

const PaginationItem = ({ value, isCurrent }: { value: number; isCurrent: boolean }) => (
    <Pagination.Item
        value={value}
        isCurrent={isCurrent}
        className={({ isSelected }) =>
            cx(
                "flex size-9 cursor-pointer items-center justify-center rounded-lg p-3 text-sm font-medium text-quaternary outline-focus-ring transition duration-100 ease-linear hover:bg-primary_hover hover:text-secondary focus-visible:z-10 focus-visible:bg-primary_hover focus-visible:outline-2 focus-visible:outline-offset-2",
                isSelected && "bg-primary_hover text-secondary",
            )
        }
    >
        {value}
    </Pagination.Item>
);

/** Campo "Página [n]": aplica ao sair do campo ou no Enter, limitado a 1..total (texto inválido volta à página atual). */
function PageInput({ page, total, onPageChange }: { page: number; total: number; onPageChange?: (page: number) => void }) {
    const [draft, setDraft] = useState(String(page));

    useEffect(() => setDraft(String(page)), [page]);

    function commit() {
        const value = Number.parseInt(draft, 10);
        if (Number.isNaN(value)) return setDraft(String(page));
        const next = Math.min(Math.max(value, 1), total);
        setDraft(String(next));
        if (next !== page) onPageChange?.(next);
    }

    return (
        <InputBase
            aria-label="Página"
            inputMode="numeric"
            value={draft}
            onChange={(event) => setDraft(event.target.value.replace(/\D/g, ""))}
            onBlur={commit}
            onKeyDown={(event: KeyboardEvent) => event.key === "Enter" && commit()}
            size="sm"
            wrapperClassName="min-w-9"
            inputClassName="text-center min-w-9 field-sizing-content"
        />
    );
}

interface PaginationCardAdvancedProps {
    /** Página atual (começa em 1). */
    page?: number;
    /** Total de páginas. */
    total?: number;
    className?: string;
    onPageChange?: (page: number) => void;
    /** Com os dois, mostra o seletor "Linhas por página". */
    pageSize?: number;
    onPageSizeChange?: (pageSize: number) => void;
}

/** Tamanho padrão das tabelas e as opções do seletor. */
export const PAGE_SIZE_OPTIONS = [10, 20, 50];
export const DEFAULT_PAGE_SIZE = 10;

const PageSizeSelect = ({ pageSize, onPageSizeChange }: Pick<PaginationCardAdvancedProps, "pageSize" | "onPageSizeChange">) =>
    pageSize && onPageSizeChange ? (
        <div className="flex items-center gap-2 text-sm font-medium whitespace-nowrap text-fg-secondary">
            <span className="max-md:hidden">Linhas por página</span>
            <Select
                label="Linhas por página"
                hideLabel
                size="sm"
                className="w-20"
                value={String(pageSize)}
                onChange={(value) => onPageSizeChange(Number(value))}
                options={PAGE_SIZE_OPTIONS.map((size) => ({ id: String(size), label: String(size) }))}
            />
        </div>
    ) : null;

export const PaginationCardAdvanced = ({ page = 1, total = 1, className, onPageChange, pageSize, onPageSizeChange }: PaginationCardAdvancedProps) => (
    <div className={cx("border-t border-secondary px-4 py-3 md:px-6 md:pt-3 md:pb-4", className)}>
        <Pagination.Root page={page} total={total} onPageChange={onPageChange} className="flex items-center gap-3">
            <div className="hidden items-center gap-2 text-sm font-medium whitespace-nowrap text-fg-secondary md:flex">
                Página
                <PageInput page={page} total={total} onPageChange={onPageChange} />
                de {total}
            </div>
            <PageSizeSelect pageSize={pageSize} onPageSizeChange={onPageSizeChange} />

            <div className="flex flex-1 items-center gap-4 md:ml-auto md:justify-end">
                <div className="flex gap-2">
                    <Button
                        iconLeading={ChevronLeftDouble}
                        color="secondary"
                        size="sm"
                        aria-label="Primeira página"
                        isDisabled={page === 1}
                        onClick={() => onPageChange?.(1)}
                    />
                    <Pagination.PrevTrigger asChild>
                        <Button iconLeading={ChevronLeft} color="secondary" size="sm" aria-label="Página anterior" />
                    </Pagination.PrevTrigger>
                </div>

                <Pagination.Context>
                    {({ pages, currentPage, total }) => (
                        <>
                            <div className="hidden justify-center gap-0.5 md:flex">
                                {pages.map((page, index) =>
                                    page.type === "page" ? (
                                        <PaginationItem key={index} {...page} />
                                    ) : (
                                        <Pagination.Ellipsis key={index} className="flex size-9 shrink-0 items-center justify-center text-tertiary">
                                            &#8230;
                                        </Pagination.Ellipsis>
                                    ),
                                )}
                            </div>

                            <div className="flex flex-1 justify-center text-sm whitespace-pre text-fg-secondary md:hidden">
                                Página <span className="font-medium">{currentPage}</span> de <span className="font-medium">{total}</span>
                            </div>
                        </>
                    )}
                </Pagination.Context>

                <div className="flex gap-2">
                    <Pagination.NextTrigger asChild>
                        <Button iconLeading={ChevronRight} color="secondary" size="sm" aria-label="Próxima página" />
                    </Pagination.NextTrigger>
                    <Button
                        iconLeading={ChevronRightDouble}
                        color="secondary"
                        size="sm"
                        aria-label="Última página"
                        isDisabled={page === total}
                        onClick={() => onPageChange?.(total)}
                    />
                </div>
            </div>
        </Pagination.Root>
    </div>
);

/** Figma "Pagination" da área do afiliado: "Anterior" à esquerda, números no centro e "Próxima" à direita. */
export const PaginationCardDefault = ({ page = 1, total = 1, className, onPageChange, pageSize, onPageSizeChange }: PaginationCardAdvancedProps) => (
    <div className={cx("border-t border-secondary px-4 pt-3 pb-4 md:px-6", className)}>
        <Pagination.Root page={page} total={total} onPageChange={onPageChange} className="flex items-center gap-3">
            <div className="flex flex-1">
                <Pagination.PrevTrigger asChild>
                    <Button iconLeading={ArrowLeft} color="secondary" size="sm">
                        <span className="max-md:hidden">Anterior</span>
                    </Button>
                </Pagination.PrevTrigger>
            </div>

            <Pagination.Context>
                {({ pages, currentPage, total }) => (
                    <>
                        <div className="hidden justify-center gap-0.5 md:flex">
                            {pages.map((page, index) =>
                                page.type === "page" ? (
                                    <PaginationItem key={index} {...page} />
                                ) : (
                                    <Pagination.Ellipsis key={index} className="flex size-9 shrink-0 items-center justify-center text-tertiary">
                                        &#8230;
                                    </Pagination.Ellipsis>
                                ),
                            )}
                        </div>
                        <div className="text-sm whitespace-pre text-fg-secondary md:hidden">
                            Página <span className="font-medium">{currentPage}</span> de <span className="font-medium">{total}</span>
                        </div>
                    </>
                )}
            </Pagination.Context>

            <div className="flex flex-1 items-center justify-end gap-3">
                <PageSizeSelect pageSize={pageSize} onPageSizeChange={onPageSizeChange} />
                <Pagination.NextTrigger asChild>
                    <Button iconTrailing={ArrowRight} color="secondary" size="sm">
                        <span className="max-md:hidden">Próxima</span>
                    </Button>
                </Pagination.NextTrigger>
            </div>
        </Pagination.Root>
    </div>
);

/** Paginação feita no front, para listas que já vêm inteiras da API (Ganhos, convites, equipe...).
 *  O hook só guarda página e tamanho, então pode ficar no topo do componente, antes de qualquer return. */
export function useClientPager() {
    const [page, setPage] = useState(1);
    const [pageSize, setPageSize] = useState(DEFAULT_PAGE_SIZE);
    return {
        pageSize,
        /** Fatia da página atual (a página volta para a última que existe se a lista encolher). */
        slice<T>(items: T[]) {
            const last = Math.max(1, Math.ceil(items.length / pageSize));
            const current = Math.min(page, last);
            return items.slice((current - 1) * pageSize, current * pageSize);
        },
        footer(totalItems: number, variant: "advanced" | "default" = "advanced") {
            if (totalItems <= PAGE_SIZE_OPTIONS[0]) return null;
            const totalPages = Math.max(1, Math.ceil(totalItems / pageSize));
            const props = {
                page: Math.min(page, totalPages),
                total: totalPages,
                onPageChange: setPage,
                pageSize,
                onPageSizeChange: (size: number) => {
                    setPageSize(size);
                    setPage(1);
                },
            };
            return variant === "default" ? <PaginationCardDefault {...props} /> : <PaginationCardAdvanced {...props} />;
        },
    };
}
