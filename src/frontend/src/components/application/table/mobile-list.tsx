// Tabela no celular: cada linha vira um card com o principal. Com onOpen, tocar abre o mesmo detalhe do olho da
// tabela; sem ele (telas sem detalhe, como as do afiliado), o card só mostra.
import type { ReactNode } from "react";

interface MobileListProps<T> {
    items: T[];
    getKey: (item: T) => string;
    /** Abre o detalhe do item (o mesmo do olho da tabela). */
    onOpen?: (item: T) => void;
    /** Rótulo do card para leitor de tela quando abre o detalhe, ex.: "Ver detalhes da indicação de Ana". */
    getLabel?: (item: T) => string;
    /** Conteúdo do card: título e linhas à esquerda, status e valor à direita. */
    children: (item: T) => ReactNode;
    /** Ações ao lado do card (ex.: menu da linha), fora do botão que abre o detalhe. */
    actions?: (item: T) => ReactNode;
}

const CARD = "flex min-w-0 flex-1 items-start justify-between gap-4 px-4 py-3 text-left";

export function MobileList<T>({ items, getKey, onOpen, getLabel, children, actions }: MobileListProps<T>) {
    return (
        <ul className="divide-y divide-secondary md:hidden">
            {items.map((item) => (
                <li key={getKey(item)} className="flex items-center gap-2 pr-2">
                    {onOpen ? (
                        <button
                            type="button"
                            aria-label={getLabel?.(item)}
                            onClick={() => onOpen(item)}
                            className={`${CARD} outline-focus-ring hover:bg-primary_hover focus-visible:outline-2 focus-visible:-outline-offset-2`}
                        >
                            {children(item)}
                        </button>
                    ) : (
                        <div className={CARD}>{children(item)}</div>
                    )}
                    {actions?.(item)}
                </li>
            ))}
        </ul>
    );
}
