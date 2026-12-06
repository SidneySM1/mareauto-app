// Kanban {columns, …} (PLANO §3.23) — quadro de colunas com arrastar e soltar.
//
// Arrastar usa o HTML5 Drag and Drop nativo (`draggable`), NÃO @dnd-kit: a biblioteca não está nas
// dependências e `package.json` é do integrador (PLANO §3). O quadro só existe no desktop (TELAS §3.4:
// no celular o status muda pelo botão do card), e o DnD nativo cobre exatamente esse caso.
// Acessibilidade: cada card também tem um menu "Mover para", então nada depende de arrastar.
import { type ReactNode, useState } from "react";
import { Dropdown } from "@/components/base/dropdown/dropdown";
import { cx } from "@/utils/cx";

export interface KanbanColumn<T> {
    id: string;
    label: string;
    total: number;
    items: T[];
    /** Texto discreto sob o título (ex.: "2 atrasadas"). */
    hint?: string;
    /** Barra de cor no topo da coluna; só tokens semânticos. */
    accentClassName?: string;
}

export interface KanbanProps<T> {
    columns: KanbanColumn<T>[];
    getKey: (item: T) => string;
    renderItem: (item: T) => ReactNode;
    /** Soltar num status permitido chama isto. Sem `onMove` o quadro é só leitura. */
    onMove?: (item: T, toColumnId: string) => void;
    /** Colunas em que este item NÃO pode cair ficam apagadas durante o arraste. */
    canMove?: (item: T, toColumnId: string) => boolean;
    onOpen?: (item: T) => void;
    emptyColumnLabel?: string;
    className?: string;
}

export function Kanban<T>({
    columns,
    getKey,
    renderItem,
    onMove,
    canMove,
    onOpen,
    emptyColumnLabel = "Nada aqui",
    className,
}: KanbanProps<T>) {
    const [arrastando, setArrastando] = useState<T | null>(null);
    const [sobre, setSobre] = useState<string | null>(null);

    const permitido = (item: T | null, colunaId: string) => !!item && !!onMove && (canMove ? canMove(item, colunaId) : true);

    return (
        <div className={cx("flex gap-3 overflow-x-auto pb-2", className)}>
            {columns.map((coluna) => {
                const aceita = permitido(arrastando, coluna.id);
                const bloqueada = !!arrastando && !aceita;
                return (
                    <section
                        key={coluna.id}
                        aria-label={coluna.label}
                        onDragOver={(e) => {
                            if (!aceita) return;
                            e.preventDefault();
                            setSobre(coluna.id);
                        }}
                        onDragLeave={() => setSobre((atual) => (atual === coluna.id ? null : atual))}
                        onDrop={(e) => {
                            e.preventDefault();
                            setSobre(null);
                            if (arrastando && aceita) onMove?.(arrastando, coluna.id);
                            setArrastando(null);
                        }}
                        className={cx(
                            "flex w-72 shrink-0 flex-col gap-2 rounded-xl bg-secondary p-2 motion-safe:transition-colors",
                            sobre === coluna.id && "ring-2 ring-brand",
                            bloqueada && "opacity-40",
                        )}
                    >
                        <header className="flex flex-col gap-0.5 px-1 pt-1">
                            {coluna.accentClassName && <span className={cx("mb-1 h-1 w-10 rounded-full", coluna.accentClassName)} />}
                            <div className="flex items-baseline justify-between gap-2">
                                <h3 className="truncate text-sm font-semibold text-primary">{coluna.label}</h3>
                                <span className="text-xs text-tertiary tabular-nums">{coluna.total}</span>
                            </div>
                            {coluna.hint && <span className="text-xs text-tertiary">{coluna.hint}</span>}
                        </header>

                        <div className="flex min-h-24 flex-col gap-2">
                            {coluna.items.length === 0 ? (
                                <p className="px-1 py-6 text-center text-xs text-quaternary">{emptyColumnLabel}</p>
                            ) : (
                                coluna.items.map((item) => (
                                    <article
                                        key={getKey(item)}
                                        draggable={!!onMove}
                                        onDragStart={() => setArrastando(item)}
                                        onDragEnd={() => {
                                            setArrastando(null);
                                            setSobre(null);
                                        }}
                                        className={cx(
                                            "group relative rounded-lg bg-primary ring-1 ring-secondary ring-inset",
                                            onMove && "cursor-grab active:cursor-grabbing",
                                            arrastando && getKey(arrastando) === getKey(item) && "opacity-50",
                                        )}
                                    >
                                        <button
                                            type="button"
                                            onClick={() => onOpen?.(item)}
                                            className="w-full p-2 text-left outline-focus-ring focus-visible:outline-2 focus-visible:-outline-offset-2"
                                        >
                                            {renderItem(item)}
                                        </button>

                                        {/* Alternativa ao arraste: funciona com teclado e no toque. */}
                                        {onMove && (
                                            <div className="absolute top-1 right-1">
                                                <Dropdown.Root>
                                                    <Dropdown.DotsButton aria-label={`Mover para outro status`} />
                                                    <Dropdown.Popover className="w-min">
                                                        <Dropdown.Menu
                                                            onAction={(key) => {
                                                                const destino = String(key);
                                                                if (destino !== coluna.id) onMove(item, destino);
                                                            }}
                                                        >
                                                            {columns
                                                                .filter((c) => c.id !== coluna.id && (canMove ? canMove(item, c.id) : true))
                                                                .map((c) => (
                                                                    <Dropdown.Item key={c.id} id={c.id}>
                                                                        <span className="pr-4">{c.label}</span>
                                                                    </Dropdown.Item>
                                                                ))}
                                                        </Dropdown.Menu>
                                                    </Dropdown.Popover>
                                                </Dropdown.Root>
                                            </div>
                                        )}
                                    </article>
                                ))
                            )}
                        </div>
                    </section>
                );
            })}
        </div>
    );
}
