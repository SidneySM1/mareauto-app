// Busca global (TELAS §2): abre por Ctrl/⌘ K, lupa do header ou campo da sidebar. Desktop: modal 640 px; mobile:
// tela cheia com input autofocado. Debounce 200 ms, mínimo 2 chars, ↑/↓ navega, Enter abre, Esc fecha, últimas 5
// buscas em localStorage (chave por usuário).
//
// A fundação não conhece o backend de busca: o módulo `busca` pluga os resultados por `registerCommandSource(...)`
// (devolvendo ReactNode com `CommandGroup`/`CommandItem`) ou passando `renderResults` ao componente. Sem fonte
// registrada, a paleta responde vazio com a dica e, se o texto for uma placa válida, oferece "Nova entrada com a placa".
import { type FC, type KeyboardEvent, type ReactNode, useCallback, useEffect, useMemo, useRef, useState, useSyncExternalStore } from "react";
import { ArrowRight, ClockRewind, CornerDownLeft, Plus, SearchLg, XClose } from "@untitledui/icons";
import { Dialog as AriaDialog, Modal as AriaModal, ModalOverlay as AriaModalOverlay } from "react-aria-components";
import { useNavigate } from "react-router";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { useAuth } from "@/lib/auth";
import { cx } from "@/utils/cx";
import { formatPlate, looksLikePlate, normalizePlate } from "@/utils/plate";

// ── Estado global (abrir de qualquer lugar: header, sidebar, 404, atalho) ──────────────────────────
interface PaletteState {
    open: boolean;
    initialQuery: string;
}

let paletteState: PaletteState = { open: false, initialQuery: "" };
const paletteListeners = new Set<() => void>();
const emitPalette = () => paletteListeners.forEach((listener) => listener());

export const commandPalette = {
    open(initialQuery = "") {
        paletteState = { open: true, initialQuery };
        emitPalette();
    },
    close() {
        if (!paletteState.open) return;
        paletteState = { ...paletteState, open: false };
        emitPalette();
    },
    toggle() {
        paletteState.open ? commandPalette.close() : commandPalette.open();
    },
    getState: () => paletteState,
    subscribe(listener: () => void) {
        paletteListeners.add(listener);
        return () => paletteListeners.delete(listener);
    },
};

export function useCommandPalette() {
    const state = useSyncExternalStore(commandPalette.subscribe, commandPalette.getState, commandPalette.getState);
    return { isOpen: state.open, open: commandPalette.open, close: commandPalette.close, toggle: commandPalette.toggle };
}

// ── Fontes de resultado (módulo `busca`) ───────────────────────────────────
export interface CommandSearchContext {
    query: string;
    signal: AbortSignal;
    close: () => void;
    navigate: (to: string) => void;
}

export interface CommandSource {
    key: string;
    /** Devolve o ReactNode com os resultados (use `CommandGroup`/`CommandItem`), ou null para "Nada encontrado". */
    search: (ctx: CommandSearchContext) => Promise<ReactNode | null>;
    /** Texto da dica mostrado antes de digitar (sobrescreve o padrão). */
    hint?: string;
}

let sources: CommandSource[] = [];
const sourceListeners = new Set<() => void>();

export function registerCommandSource(source: CommandSource) {
    sources = [...sources.filter((s) => s.key !== source.key), source];
    sourceListeners.forEach((listener) => listener());
    return () => {
        sources = sources.filter((s) => s.key !== source.key);
        sourceListeners.forEach((listener) => listener());
    };
}

export const getCommandSources = () => sources;

function useCommandSources() {
    return useSyncExternalStore(
        (listener) => {
            sourceListeners.add(listener);
            return () => sourceListeners.delete(listener);
        },
        () => sources,
        () => sources,
    );
}

// ── Itens de resultado (navegação por teclado via data-command-item) ────────
export interface CommandItemProps {
    title: ReactNode;
    description?: ReactNode;
    icon?: FC<{ className?: string }> | ReactNode;
    /** Lado direito (badge de status, placa…). */
    trailing?: ReactNode;
    href?: string;
    onSelect?: () => void;
    className?: string;
}

/** Linha de resultado. Com `href` navega (e fecha); com `onSelect` executa (e fecha). */
export function CommandItem({ title, description, icon, trailing, href, onSelect, className }: CommandItemProps) {
    const navigate = useNavigate();
    const Icon = icon;
    const iconNode = typeof Icon === "function" ? <Icon className="size-5 text-fg-quaternary" /> : Icon;

    return (
        <button
            type="button"
            role="option"
            aria-selected={false}
            data-command-item
            onClick={() => {
                if (href) navigate(href);
                onSelect?.();
                commandPalette.close();
            }}
            className={cx(
                "flex min-h-11 w-full items-center gap-3 rounded-lg px-3 py-2 text-left text-sm text-primary outline-hidden transition",
                "hover:bg-primary_hover data-[active=true]:bg-secondary",
                className,
            )}
        >
            {iconNode && <span className="flex size-9 shrink-0 items-center justify-center rounded-lg bg-secondary">{iconNode}</span>}
            <span className="min-w-0 flex-1">
                <span className="block truncate font-medium">{title}</span>
                {description && <span className="block truncate text-xs text-tertiary">{description}</span>}
            </span>
            {trailing}
            <CornerDownLeft className="hidden size-4 shrink-0 text-fg-quaternary in-data-[active=true]:block" aria-hidden="true" />
        </button>
    );
}

export function CommandGroup({ title, children, className }: { title: string; children: ReactNode; className?: string }) {
    return (
        <div role="group" aria-label={title} className={cx("flex flex-col gap-0.5", className)}>
            <p className="px-3 pt-2 pb-1 text-xs font-semibold tracking-wide text-tertiary uppercase">{title}</p>
            {children}
        </div>
    );
}

// ── Últimas buscas ─────────────────────────────────────────────────────────
const RECENT_MAX = 5;
const recentKey = (userId: string | null | undefined) => `mare_recent_searches:${userId ?? "anon"}`;

function readRecent(userId: string | null | undefined): string[] {
    try {
        const list = JSON.parse(localStorage.getItem(recentKey(userId)) ?? "[]");
        return Array.isArray(list) ? list.filter((x) => typeof x === "string").slice(0, RECENT_MAX) : [];
    } catch {
        return [];
    }
}

function pushRecent(userId: string | null | undefined, query: string) {
    const q = query.trim();
    if (q.length < 2) return;
    try {
        const list = [q, ...readRecent(userId).filter((x) => x.toLowerCase() !== q.toLowerCase())].slice(0, RECENT_MAX);
        localStorage.setItem(recentKey(userId), JSON.stringify(list));
    } catch {
        // sem armazenamento, sem histórico
    }
}

// ── Componente ─────────────────────────────────────────────────────────────
export interface CommandRenderContext {
    query: string;
    results: ReactNode | null;
    isLoading: boolean;
    error: unknown;
    hasSource: boolean;
    close: () => void;
    navigate: (to: string) => void;
}

export interface CommandPaletteProps {
    /** Substitui a renderização padrão dos resultados (o módulo `busca` pode preferir `registerCommandSource`). */
    renderResults?: (ctx: CommandRenderContext) => ReactNode;
    placeholder?: string;
}

const DEFAULT_HINT = "Digite placa, telefone, nome ou nº da OS";
const MIN_CHARS = 2;
const DEBOUNCE_MS = 200;

export function CommandPalette({ renderResults, placeholder = "Buscar OS, placa, cliente…" }: CommandPaletteProps) {
    const { isOpen, close } = useCommandPalette();
    const state = useSyncExternalStore(commandPalette.subscribe, commandPalette.getState, commandPalette.getState);
    if (!isOpen) return null;
    return <PaletteDialog key={state.initialQuery} initialQuery={state.initialQuery} close={close} renderResults={renderResults} placeholder={placeholder} />;
}

interface PaletteDialogProps extends Required<Pick<CommandPaletteProps, "placeholder">> {
    initialQuery: string;
    close: () => void;
    renderResults?: CommandPaletteProps["renderResults"];
}

function PaletteDialog({ initialQuery, close, renderResults, placeholder }: PaletteDialogProps) {
    const navigate = useNavigate();
    const { user, can } = useAuth();
    const registered = useCommandSources();
    const [query, setQuery] = useState(initialQuery);
    const [debounced, setDebounced] = useState(initialQuery);
    const [results, setResults] = useState<ReactNode | null>(null);
    const [isLoading, setLoading] = useState(false);
    const [error, setError] = useState<unknown>(null);
    const [activeIndex, setActiveIndex] = useState(0);
    const listRef = useRef<HTMLDivElement>(null);
    const inputRef = useRef<HTMLInputElement>(null);
    const [recent, setRecent] = useState(() => readRecent(user?.id));

    const go = useCallback(
        (to: string) => {
            navigate(to);
            close();
        },
        [navigate, close],
    );

    // Debounce
    useEffect(() => {
        const id = window.setTimeout(() => setDebounced(query.trim()), DEBOUNCE_MS);
        return () => window.clearTimeout(id);
    }, [query]);

    // Busca nas fontes registradas
    useEffect(() => {
        if (debounced.length < MIN_CHARS || registered.length === 0) {
            setResults(null);
            setLoading(false);
            setError(null);
            return;
        }
        const controller = new AbortController();
        setLoading(true);
        setError(null);
        Promise.all(registered.map((source) => source.search({ query: debounced, signal: controller.signal, close, navigate: go })))
            .then((nodes) => {
                if (controller.signal.aborted) return;
                const found = nodes.filter((node) => node !== null && node !== undefined);
                setResults(found.length ? <>{found}</> : null);
                pushRecent(user?.id, debounced);
            })
            .catch((err) => {
                if (controller.signal.aborted) return;
                setError(err);
                setResults(null);
            })
            .finally(() => !controller.signal.aborted && setLoading(false));
        return () => controller.abort();
    }, [debounced, registered, close, go, user?.id]);

    // Seleção por teclado: marca o item ativo entre os [data-command-item] renderizados
    useEffect(() => {
        const items = listRef.current?.querySelectorAll<HTMLElement>("[data-command-item]") ?? [];
        items.forEach((el, index) => {
            const active = index === activeIndex;
            // Cada linha precisa de um id para o `aria-activedescendant` abaixo poder apontar.
            // `||=` respeita um id que a própria linha tenha definido.
            el.id ||= `command-item-${index}`;
            el.dataset.active = active ? "true" : "false";
            el.setAttribute("aria-selected", String(active));
            if (active) el.scrollIntoView({ block: "nearest" });
        });
        // O foco NUNCA sai do campo de texto (é um combobox), então marcar a linha com
        // `aria-selected` não basta: sem `aria-activedescendant` o leitor de tela não ANUNCIA nada
        // ao navegar com ↑ e ↓, e quem não enxerga fica apertando seta no escuro.
        inputRef.current?.setAttribute("aria-activedescendant", items[activeIndex]?.id ?? "");
    }, [activeIndex, results, debounced, isLoading, recent]);

    useEffect(() => setActiveIndex(0), [debounced, results]);

    const onKeyDown = (event: KeyboardEvent<HTMLInputElement>) => {
        const items = listRef.current?.querySelectorAll<HTMLElement>("[data-command-item]") ?? [];
        if (event.key === "ArrowDown") {
            event.preventDefault();
            setActiveIndex((i) => (items.length ? (i + 1) % items.length : 0));
        } else if (event.key === "ArrowUp") {
            event.preventDefault();
            setActiveIndex((i) => (items.length ? (i - 1 + items.length) % items.length : 0));
        } else if (event.key === "Enter") {
            const el = items[activeIndex];
            if (el) {
                event.preventDefault();
                pushRecent(user?.id, query);
                el.click();
            }
        }
    };

    const hasSource = registered.length > 0;
    const hint = registered.find((s) => s.hint)?.hint ?? DEFAULT_HINT;
    const plate = looksLikePlate(debounced) ? normalizePlate(debounced) : null;
    const canCreate = can("os.criar");

    const defaultBody = useMemo(() => {
        if (debounced.length < MIN_CHARS) {
            return (
                <div className="flex flex-col gap-1 px-1 py-2">
                    <p className="px-3 py-2 text-sm text-tertiary">{hint}</p>
                    {recent.length > 0 && (
                        <CommandGroup title="Buscas recentes">
                            {recent.map((item) => (
                                <CommandItem key={item} icon={ClockRewind} title={item} onSelect={() => setQuery(item)} className="[&_svg:last-child]:hidden" />
                            ))}
                            <button
                                type="button"
                                onClick={() => {
                                    try {
                                        localStorage.removeItem(recentKey(user?.id));
                                    } catch {
                                        // sem armazenamento
                                    }
                                    setRecent([]);
                                }}
                                className="self-start px-3 py-2 text-xs text-tertiary hover:text-secondary"
                            >
                                Limpar histórico
                            </button>
                        </CommandGroup>
                    )}
                </div>
            );
        }
        if (isLoading) return <SkeletonList variant="line" count={3} className="px-3 py-3" />;
        return (
            <div className="flex flex-col gap-1 px-1 py-2">
                {plate && canCreate && !hasSource && (
                    <CommandGroup title="Ações">
                        <CommandItem
                            icon={Plus}
                            title={`Nova entrada com a placa ${formatPlate(plate)}`}
                            description="Abre o assistente de Nova entrada com a placa preenchida"
                            href={`/os/nova?placa=${plate}`}
                        />
                    </CommandGroup>
                )}
                {error ? (
                    <p className="px-3 py-3 text-sm text-error-primary">Não deu para buscar agora. Tente de novo.</p>
                ) : results ? (
                    results
                ) : (
                    <div className="flex flex-col gap-1 px-3 py-3 text-sm text-tertiary">
                        <p>{hasSource ? `Nada encontrado para “${debounced}”.` : "A busca global ainda não está disponível nesta versão."}</p>
                        {!hasSource && <p className="text-xs">{hint}</p>}
                        {plate && canCreate && hasSource && (
                            <CommandItem icon={Plus} title={`Nova entrada com a placa ${formatPlate(plate)}`} href={`/os/nova?placa=${plate}`} />
                        )}
                    </div>
                )}
            </div>
        );
    }, [debounced, hint, recent, isLoading, plate, canCreate, hasSource, error, results, user?.id]);

    const body = renderResults ? renderResults({ query: debounced, results, isLoading, error, hasSource, close, navigate: go }) : defaultBody;

    return (
        <AriaModalOverlay
            isOpen
            isDismissable
            onOpenChange={(open) => !open && close()}
            className="fixed inset-0 z-50 flex items-start justify-center bg-overlay/70 outline-hidden duration-200 ease-out animate-in fade-in sm:px-4 sm:pt-[10vh]"
        >
            <AriaModal className="flex h-dvh w-full flex-col bg-primary shadow-xl outline-hidden duration-200 ease-out animate-in sm:h-auto sm:max-h-[70vh] sm:max-w-[640px] sm:rounded-2xl sm:zoom-in-95 dark:ring-1 dark:ring-secondary_alt">
                <AriaDialog aria-label="Busca global" className="flex min-h-0 flex-1 flex-col outline-hidden">
                    <div className="flex items-center gap-2 border-b border-secondary px-3 py-2 sm:px-4">
                        <SearchLg className="size-5 shrink-0 text-fg-quaternary" aria-hidden="true" />
                        <input
                            ref={inputRef}
                            autoFocus
                            role="combobox"
                            aria-expanded
                            aria-controls="command-palette-results"
                            aria-autocomplete="list"
                            value={query}
                            onChange={(event) => setQuery(event.target.value)}
                            onKeyDown={onKeyDown}
                            placeholder={placeholder}
                            autoComplete="off"
                            autoCapitalize="characters"
                            enterKeyHint="search"
                            className="min-h-11 flex-1 bg-transparent text-md text-primary outline-hidden placeholder:text-placeholder"
                        />
                        {query && (
                            <button
                                type="button"
                                onClick={() => setQuery("")}
                                aria-label="Limpar"
                                className="flex size-11 items-center justify-center rounded-lg text-fg-quaternary hover:bg-primary_hover"
                            >
                                <XClose className="size-5" />
                            </button>
                        )}
                        <button
                            type="button"
                            onClick={close}
                            className="hidden h-8 items-center rounded-md px-2 text-xs font-medium text-tertiary ring-1 ring-secondary hover:bg-primary_hover sm:flex"
                        >
                            Esc
                        </button>
                        <button
                            type="button"
                            onClick={close}
                            aria-label="Fechar"
                            className="flex size-11 items-center justify-center rounded-lg text-fg-quaternary hover:bg-primary_hover sm:hidden"
                        >
                            <XClose className="size-5" />
                        </button>
                    </div>
                    <div id="command-palette-results" ref={listRef} role="listbox" aria-label="Resultados" className="min-h-0 flex-1 overflow-y-auto pb-safe">
                        {body}
                    </div>
                    <div className="hidden items-center justify-between border-t border-secondary px-4 py-2 text-xs text-tertiary sm:flex">
                        <span>
                            <kbd className="rounded bg-secondary px-1">↑</kbd> <kbd className="rounded bg-secondary px-1">↓</kbd> navegar ·{" "}
                            <kbd className="rounded bg-secondary px-1">Enter</kbd> abrir
                        </span>
                        <span className="flex items-center gap-1">
                            Ordens de serviço · Veículos · Clientes <ArrowRight className="size-3" aria-hidden="true" />
                        </span>
                    </div>
                </AriaDialog>
            </AriaModal>
        </AriaModalOverlay>
    );
}
