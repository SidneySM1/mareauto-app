// Fila de saída (TELAS §3.26, aba Fila; MSG-08): tabela no desktop, cards no celular, com status,
// motivo de supressão, tentativas, erro e as ações Reenviar/Cancelar. Reenviar ignora o dedupe;
// nunca o opt-out (reconferido no envio pelo OutboxWorker).
import { useState } from "react";
import { AlertTriangle, RefreshCw01, XClose } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { MobileList } from "@/components/application/table/mobile-list";
import type { FilaItem } from "@/lib/api/mensagens";
import { OUTBOX_STATUS_COLORS } from "@/lib/labels/mensagens";

export interface QueueTableProps {
    items: FilaItem[];
    onReenviar: (item: FilaItem) => void;
    onCancelar: (item: FilaItem) => void;
    onAbrir?: (item: FilaItem) => void;
    /** Id da linha em ação (mostra o spinner só nela). */
    emAcao?: string | null;
    podeAgir?: boolean;
}

const PODE_REENVIAR: FilaItem["status"][] = ["Failed", "Suppressed", "Cancelled"];
const PODE_CANCELAR: FilaItem["status"][] = ["Pending", "Retry"];

function dataHora(iso: string) {
    return new Date(iso).toLocaleString("pt-BR", { day: "2-digit", month: "2-digit", hour: "2-digit", minute: "2-digit" });
}

function StatusBadge({ item }: { item: FilaItem }) {
    return (
        <Badge size="sm" color={OUTBOX_STATUS_COLORS[item.status]} type="pill-color">
            {item.statusRotulo}
        </Badge>
    );
}

/** Uma linha de explicação: por que não saiu, ou o erro do provedor. */
function Motivo({ item }: { item: FilaItem }) {
    const texto = item.motivoSupressao ?? item.ultimoErro;
    if (!texto) return null;
    return (
        <p className="flex items-start gap-1 text-xs text-tertiary">
            <AlertTriangle className="mt-0.5 size-3.5 shrink-0 text-fg-warning-primary" />
            <span className="line-clamp-2">{texto}</span>
        </p>
    );
}

function Acoes({ item, onReenviar, onCancelar, emAcao, podeAgir }: Omit<QueueTableProps, "items" | "onAbrir"> & { item: FilaItem }) {
    if (!podeAgir) return null;
    const carregando = emAcao === item.id;
    return (
        <div className="flex items-center gap-1">
            {PODE_REENVIAR.includes(item.status) && (
                <Button size="sm" color="tertiary" iconLeading={RefreshCw01} isLoading={carregando} onClick={() => onReenviar(item)}>
                    Reenviar
                </Button>
            )}
            {PODE_CANCELAR.includes(item.status) && (
                <Button size="sm" color="tertiary" iconLeading={XClose} isLoading={carregando} onClick={() => onCancelar(item)}>
                    Cancelar
                </Button>
            )}
        </div>
    );
}

export function QueueTable({ items, onReenviar, onCancelar, onAbrir, emAcao, podeAgir = true }: QueueTableProps) {
    const [expandido, setExpandido] = useState<string | null>(null);

    return (
        <div className="overflow-hidden rounded-xl bg-primary shadow-xs ring-1 ring-secondary ring-inset">
            {/* Celular: cards (TELAS §0) */}
            <MobileList
                items={items}
                getKey={(i) => i.id}
                onOpen={onAbrir}
                getLabel={(i) => `Ver mensagem de ${i.eventRotulo} para ${i.destino}`}
                actions={(item) => <Acoes item={item} onReenviar={onReenviar} onCancelar={onCancelar} emAcao={emAcao} podeAgir={podeAgir} />}
            >
                {(item) => (
                    <>
                        <div className="flex min-w-0 flex-col gap-1">
                            <span className="truncate text-sm font-medium text-primary">{item.eventRotulo}</span>
                            <span className="truncate text-xs text-tertiary">{item.destino}</span>
                            <Motivo item={item} />
                        </div>
                        <div className="flex shrink-0 flex-col items-end gap-1">
                            <StatusBadge item={item} />
                            <span className="text-xs text-tertiary tabular-nums">{dataHora(item.agendadaPara)}</span>
                            {item.tentativas > 0 && <span className="text-xs text-tertiary">{item.tentativas}ª tentativa</span>}
                        </div>
                    </>
                )}
            </MobileList>

            {/* Desktop: tabela */}
            <div className="hidden overflow-x-auto md:block">
                <table className="w-full min-w-[720px] text-sm">
                    <thead>
                        <tr className="border-b border-secondary bg-secondary text-left text-xs font-semibold text-tertiary">
                            <th scope="col" className="px-4 py-3">Evento</th>
                            <th scope="col" className="px-4 py-3">Destino</th>
                            <th scope="col" className="px-4 py-3">Canal</th>
                            <th scope="col" className="px-4 py-3">Agendada</th>
                            <th scope="col" className="px-4 py-3">Status</th>
                            <th scope="col" className="px-4 py-3">Tent.</th>
                            <th scope="col" className="px-4 py-3 text-right">Ações</th>
                        </tr>
                    </thead>
                    <tbody className="divide-y divide-secondary">
                        {items.map((item) => (
                            <tr key={item.id} className="align-top hover:bg-primary_hover">
                                <td className="px-4 py-3">
                                    <button
                                        type="button"
                                        onClick={() => (onAbrir ? onAbrir(item) : setExpandido(expandido === item.id ? null : item.id))}
                                        className="text-left font-medium text-primary outline-focus-ring hover:underline focus-visible:outline-2"
                                    >
                                        {item.eventRotulo}
                                    </button>
                                    {item.entidade && <p className="text-xs text-tertiary">{item.entidade.rotulo}</p>}
                                    {item.marketing && <p className="text-xs text-brand-secondary">Marketing</p>}
                                    {expandido === item.id && <Motivo item={item} />}
                                </td>
                                <td className="px-4 py-3 text-secondary">{item.destino}</td>
                                <td className="px-4 py-3 text-tertiary">{item.canalRotulo}</td>
                                <td className="px-4 py-3 text-tertiary tabular-nums">{dataHora(item.agendadaPara)}</td>
                                <td className="px-4 py-3">
                                    <StatusBadge item={item} />
                                    <div className="mt-1 max-w-56">
                                        <Motivo item={item} />
                                    </div>
                                </td>
                                <td className="px-4 py-3 text-tertiary tabular-nums">{item.tentativas}</td>
                                <td className="px-4 py-3">
                                    <div className="flex justify-end">
                                        <Acoes item={item} onReenviar={onReenviar} onCancelar={onCancelar} emAcao={emAcao} podeAgir={podeAgir} />
                                    </div>
                                </td>
                            </tr>
                        ))}
                    </tbody>
                </table>
            </div>
        </div>
    );
}
