// Busca do catálogo (PLANO §3.23: `CatalogSearch { types, onPick, autoFocus }`). Um campo, uma
// chamada: serviços, peças e kits achados sem acento, por nome, código, sinônimo e aplicação,
// ordenados pelo que a oficina mais usa (CAT-04). É o atalho do orçamento para inserir item rápido —
// escolher um kit devolve o kit, e quem insere decide expandir em itens (`catalogoApi.kits.obter`).
import { type KeyboardEvent, type ReactNode, useEffect, useMemo, useRef, useState } from "react";
import { Package, SearchLg, Tool02, XClose } from "@untitledui/icons";
import { useQuery } from "@tanstack/react-query";
import { Input as AriaInput, Group as AriaGroup, Label as AriaLabel, TextField as AriaTextField } from "react-aria-components";
import { Badge } from "@/components/base/badges/badges";
import { type CatalogKind, type CatalogoBuscaItem, catalogoApi, catalogoKeys } from "@/lib/api/catalogo";
import { useAuth } from "@/lib/auth";
import { CATALOG_KIND_COLORS, CATALOG_KIND_LABELS, tempoLabel } from "@/lib/labels/catalogo";
import { cx } from "@/utils/cx";
import { formatMoney } from "@/utils/money";

export interface CatalogSearchProps {
    /** Tipos pesquisados; vazio/ausente = os três. */
    types?: CatalogKind[];
    /** Item escolhido (clique, Enter ou toque). */
    onPick: (item: CatalogoBuscaItem) => void;
    autoFocus?: boolean;
    label?: string;
    placeholder?: string;
    /** Quantos resultados pedir (padrão 20, máx. 50 no backend). */
    limit?: number;
    /** Mantém o texto após escolher (padrão: limpa, para inserir vários seguidos). */
    keepQueryOnPick?: boolean;
    /** Linha extra abaixo da lista, ex.: "Cadastrar peça nova". */
    footer?: ReactNode;
    className?: string;
}

const ICONE: Record<CatalogKind, typeof Tool02> = {
    servico: Tool02,
    peca: Package,
    kit: Package,
};

export function CatalogSearch({
    types,
    onPick,
    autoFocus,
    label = "Buscar no catálogo",
    placeholder = "Serviço, peça ou kit — ex.: oleo, pastilha, FO-1234",
    limit = 20,
    keepQueryOnPick,
    footer,
    className,
}: CatalogSearchProps) {
    const { tenant } = useAuth();
    const [texto, setTexto] = useState("");
    const [termo, setTermo] = useState("");
    const [ativo, setAtivo] = useState(0);
    const listaRef = useRef<HTMLUListElement>(null);

    // Espera a digitação parar: a oficina digita devagar no balcão e cada tecla não vira chamada.
    useEffect(() => {
        const id = window.setTimeout(() => setTermo(texto.trim()), 250);
        return () => window.clearTimeout(id);
    }, [texto]);

    const params = useMemo(() => ({ q: termo, tipos: types, limite: limit }), [termo, types, limit]);

    const { data, isFetching, isError, refetch } = useQuery({
        queryKey: catalogoKeys.busca(tenant?.id, params),
        queryFn: ({ signal }) => catalogoApi.busca(params, signal),
        enabled: !!tenant?.id && termo.length > 0,
        staleTime: 60_000,
    });

    const itens = termo.length > 0 ? (data ?? []) : [];

    useEffect(() => setAtivo(0), [termo]);

    const escolher = (item: CatalogoBuscaItem) => {
        onPick(item);
        if (!keepQueryOnPick) {
            setTexto("");
            setTermo("");
        }
    };

    // Teclado: ↑ ↓ andam na lista, Enter escolhe, Esc limpa (desktop; no celular é toque).
    const navegar = (e: KeyboardEvent<HTMLInputElement>) => {
        if (itens.length === 0) {
            if (e.key === "Escape") setTexto("");
            return;
        }
        if (e.key === "ArrowDown") {
            e.preventDefault();
            setAtivo((i) => (i + 1) % itens.length);
        } else if (e.key === "ArrowUp") {
            e.preventDefault();
            setAtivo((i) => (i - 1 + itens.length) % itens.length);
        } else if (e.key === "Enter") {
            e.preventDefault();
            escolher(itens[ativo]);
        } else if (e.key === "Escape") {
            setTexto("");
            setTermo("");
        }
    };

    return (
        <div className={cx("flex flex-col gap-2", className)}>
            <AriaTextField value={texto} onChange={setTexto} aria-label={label} className="flex flex-col gap-1.5">
                <AriaLabel className="sr-only">{label}</AriaLabel>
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
                        autoFocus={autoFocus}
                        onKeyDown={navegar}
                        placeholder={placeholder}
                        role="combobox"
                        aria-expanded={itens.length > 0}
                        aria-controls="catalog-search-resultados"
                        className="min-w-0 flex-1 bg-transparent text-md text-primary outline-hidden placeholder:text-placeholder"
                    />
                    {texto && (
                        <button
                            type="button"
                            aria-label="Limpar busca"
                            onClick={() => {
                                setTexto("");
                                setTermo("");
                            }}
                            className="flex size-8 shrink-0 items-center justify-center rounded text-fg-quaternary outline-focus-ring hover:text-fg-quaternary_hover focus-visible:outline-2"
                        >
                            <XClose className="size-4" />
                        </button>
                    )}
                </AriaGroup>
            </AriaTextField>

            {termo.length > 0 && (
                <div className="overflow-hidden rounded-lg bg-primary ring-1 ring-secondary ring-inset">
                    {isError ? (
                        <div className="flex flex-col items-start gap-2 p-4">
                            <p className="text-sm text-tertiary">Não deu para buscar no catálogo agora.</p>
                            <button
                                type="button"
                                onClick={() => refetch()}
                                className="min-h-11 text-sm font-semibold text-brand-secondary hover:text-brand-secondary_hover"
                            >
                                Tentar de novo
                            </button>
                        </div>
                    ) : itens.length === 0 ? (
                        <p className="p-4 text-sm text-tertiary">
                            {isFetching ? "Buscando…" : "Nada encontrado. Confira o nome ou o código."}
                        </p>
                    ) : (
                        <ul id="catalog-search-resultados" ref={listaRef} role="listbox" aria-label="Resultados do catálogo" className="divide-y divide-secondary">
                            {itens.map((item, indice) => {
                                const Icone = ICONE[item.tipo];
                                return (
                                    <li key={`${item.tipo}-${item.id}`} role="option" aria-selected={indice === ativo}>
                                        <button
                                            type="button"
                                            onClick={() => escolher(item)}
                                            onMouseEnter={() => setAtivo(indice)}
                                            className={cx(
                                                "flex min-h-11 w-full items-center gap-3 px-3 py-2.5 text-left outline-focus-ring focus-visible:outline-2 focus-visible:-outline-offset-2",
                                                indice === ativo ? "bg-active" : "hover:bg-primary_hover",
                                            )}
                                        >
                                            <Icone className="size-4 shrink-0 text-fg-quaternary" aria-hidden="true" />
                                            <span className="min-w-0 flex-1">
                                                <span className="flex items-center gap-2">
                                                    <span className="truncate text-sm font-medium text-primary">{item.nome}</span>
                                                    <Badge size="sm" color={CATALOG_KIND_COLORS[item.tipo]} type="pill-color">
                                                        {CATALOG_KIND_LABELS[item.tipo]}
                                                    </Badge>
                                                </span>
                                                <span className="mt-0.5 flex flex-wrap items-center gap-x-2 text-xs text-tertiary">
                                                    <span className="font-mono">{item.codigo}</span>
                                                    {item.minutos ? <span>· {tempoLabel(item.minutos)}</span> : null}
                                                    {item.saldo !== null ? <span>· {item.saldo} em estoque</span> : null}
                                                </span>
                                            </span>
                                            <span className="shrink-0 text-sm font-semibold text-primary tabular-nums">{formatMoney(item.preco)}</span>
                                        </button>
                                    </li>
                                );
                            })}
                        </ul>
                    )}
                    {footer && <div className="border-t border-secondary p-2">{footer}</div>}
                </div>
            )}
        </div>
    );
}
