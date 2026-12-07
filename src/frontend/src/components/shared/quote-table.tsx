// Tabela de itens do orçamento (PLANO §3.23; TELAS §3.7). Desktop: tabela com descrição, qtd,
// unitário, desconto, total, urgência e ações. Mobile (< md): lista de cards com `QuantityStepper` e
// `MoneyInput`. É o mesmo dado nos dois — quem desenha a linha é o `LineItem`.
//
// Quando há round pendente (RN-14) as linhas são AGRUPADAS por round, com cabeçalho: "o que o
// cliente já aprovou" e "o que descobrimos durante o serviço" são conversas diferentes, e misturar
// as duas é como o cliente perde a confiança no orçamento.
import { type ReactNode, useMemo } from "react";
import { ClipboardCheck } from "@untitledui/icons";
import { EmptyState } from "@/components/shared/empty-state";
import { LineItem, type LineItemChange } from "@/components/shared/line-item";
import type { ItemDoOrcamento } from "@/lib/api/orcamento";
import { cx } from "@/utils/cx";
import { formatMoney } from "@/utils/money";

export interface QuoteTableProps {
    itens: ItemDoOrcamento[];
    readOnly?: boolean;
    showExecution?: boolean;
    /** Round já enviado ao cliente: os acima dele são destacados como "aguardando autorização". */
    roundAtual?: number;
    onChange?: (itemId: string, change: LineItemChange) => void;
    onRemove?: (itemId: string) => void;
    onPhotos?: (itemId: string) => void;
    /** Ação extra por item (ex.: "Retornou do terceiro"). */
    itemExtra?: (item: ItemDoOrcamento) => ReactNode;
    /** Ids das linhas alteradas e ainda não salvas (o editor usa para marcar). */
    dirtyIds?: readonly string[];
    /** Conteúdo do estado vazio (ex.: dica de usar a busca do catálogo). */
    emptyAction?: ReactNode;
    className?: string;
}

export function QuoteTable({
    itens,
    readOnly,
    showExecution,
    roundAtual = 1,
    onChange,
    onRemove,
    onPhotos,
    itemExtra,
    dirtyIds,
    emptyAction,
    className,
}: QuoteTableProps) {
    const grupos = useMemo(() => {
        const porRound = new Map<number, ItemDoOrcamento[]>();
        for (const item of itens) {
            const lista = porRound.get(item.round) ?? [];
            lista.push(item);
            porRound.set(item.round, lista);
        }
        return [...porRound.entries()].sort((a, b) => a[0] - b[0]);
    }, [itens]);

    if (itens.length === 0) {
        return (
            <EmptyState
                compact
                icon={ClipboardCheck}
                title="Nenhum item no orçamento"
                description="Use a busca do catálogo acima para adicionar serviços, peças e kits. Enter adiciona e mantém o foco."
                action={emptyAction}
            />
        );
    }

    const temVariosRounds = grupos.length > 1;
    const sujas = new Set(dirtyIds ?? []);

    return (
        <div className={cx("flex flex-col gap-4", className)}>
            {grupos.map(([round, linhas]) => (
                <section key={round} className="flex flex-col gap-2">
                    {temVariosRounds && (
                        <header className="flex flex-wrap items-center justify-between gap-2">
                            <h3 className="text-sm font-semibold text-primary">
                                {round === 1 ? "Orçamento original" : `Serviço adicional (round ${round})`}
                            </h3>
                            <span className="text-xs text-tertiary">
                                {round > roundAtual
                                    ? "Ainda não enviado ao cliente"
                                    : linhas.some((l) => l.aprovacao === "Pending")
                                      ? "Aguardando autorização do cliente"
                                      : "Decidido"}
                                {" · "}
                                {formatMoney(linhas.reduce((soma, l) => soma + l.total, 0))}
                            </span>
                        </header>
                    )}

                    {/* Desktop */}
                    <div className="hidden overflow-x-auto rounded-xl bg-primary shadow-xs ring-1 ring-secondary ring-inset md:block">
                        <table className="w-full min-w-[56rem] border-collapse text-left">
                            <thead>
                                <tr className="border-b border-secondary bg-secondary">
                                    <th scope="col" className="px-4 py-2 text-xs font-semibold text-tertiary">
                                        Item
                                    </th>
                                    <th scope="col" className="px-2 py-2 text-xs font-semibold text-tertiary">
                                        Qtd.
                                    </th>
                                    <th scope="col" className="px-2 py-2 text-xs font-semibold text-tertiary">
                                        Unitário
                                    </th>
                                    <th scope="col" className="px-2 py-2 text-xs font-semibold text-tertiary">
                                        Desconto
                                    </th>
                                    <th scope="col" className="px-2 py-2 text-right text-xs font-semibold text-tertiary">
                                        Total
                                    </th>
                                    <th scope="col" className="px-2 py-2 text-xs font-semibold text-tertiary">
                                        Situação
                                    </th>
                                    <th scope="col" className="px-2 py-2 text-xs font-semibold text-tertiary">
                                        <span className="sr-only">Ações</span>
                                    </th>
                                </tr>
                            </thead>
                            <tbody>
                                {linhas.map((item) => (
                                    <LineItem
                                        key={item.id}
                                        item={item}
                                        variant="row"
                                        readOnly={readOnly}
                                        showExecution={showExecution}
                                        isDirty={sujas.has(item.id)}
                                        onChange={(change) => onChange?.(item.id, change)}
                                        onRemove={onRemove ? () => onRemove(item.id) : undefined}
                                        onPhotos={onPhotos ? () => onPhotos(item.id) : undefined}
                                        extra={itemExtra?.(item)}
                                    />
                                ))}
                            </tbody>
                        </table>
                    </div>

                    {/* Mobile */}
                    <ul className="flex flex-col gap-3 md:hidden">
                        {linhas.map((item) => (
                            <LineItem
                                key={item.id}
                                item={item}
                                variant="card"
                                readOnly={readOnly}
                                showExecution={showExecution}
                                isDirty={sujas.has(item.id)}
                                onChange={(change) => onChange?.(item.id, change)}
                                onRemove={onRemove ? () => onRemove(item.id) : undefined}
                                onPhotos={onPhotos ? () => onPhotos(item.id) : undefined}
                                extra={itemExtra?.(item)}
                            />
                        ))}
                    </ul>
                </section>
            ))}
        </div>
    );
}
