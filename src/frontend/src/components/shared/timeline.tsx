// Timeline {items} (PLANO §3.23) — linha do tempo da OS: status, mensagens (com estado na outbox),
// aceites, fotos, apontamentos, notas e tentativas de contato, em ordem inversa (OS-08).
// Um componente genérico: quem monta os itens é a aba Histórico (`GET /api/os/{id}/timeline`).
import type { FC, ReactNode } from "react";
import {
    Camera01,
    CheckCircle,
    ClipboardCheck,
    Clock,
    CurrencyDollarCircle,
    FileCheck02,
    MessageChatCircle,
    Phone,
    ShieldTick,
    Annotation,
} from "@untitledui/icons";
import type { TimelineItem as TimelineItemDto, TimelineKind } from "@/lib/api/os";
import { cx } from "@/utils/cx";

export type TimelineItem = TimelineItemDto;

const ICONES: Record<TimelineKind, FC<{ className?: string }>> = {
    status: ClipboardCheck,
    mensagem: MessageChatCircle,
    aceite: FileCheck02,
    foto: Camera01,
    apontamento: Clock,
    nota: Annotation,
    contato: Phone,
    orcamento: CheckCircle,
    pagamento: CurrencyDollarCircle,
    garantia: ShieldTick,
};

/** Cor do marcador por tipo — só tokens semânticos. */
const TONS: Record<TimelineKind, string> = {
    status: "bg-brand-primary text-brand-secondary",
    mensagem: "bg-secondary text-fg-secondary",
    aceite: "bg-success-primary text-fg-success-primary",
    foto: "bg-secondary text-fg-secondary",
    apontamento: "bg-secondary text-fg-secondary",
    nota: "bg-secondary text-fg-secondary",
    contato: "bg-secondary text-fg-secondary",
    orcamento: "bg-brand-primary text-brand-secondary",
    pagamento: "bg-success-primary text-fg-success-primary",
    garantia: "bg-secondary text-fg-secondary",
};

export interface TimelineProps {
    items: TimelineItem[];
    /** Mostra só os N primeiros (painel lateral do desktop). */
    limit?: number;
    /** Rodapé (ex.: "Ver tudo"). */
    footer?: ReactNode;
    emptyLabel?: string;
    className?: string;
}

function quando(iso: string) {
    const d = new Date(iso);
    if (Number.isNaN(d.getTime())) return "";
    return d.toLocaleString("pt-BR", { day: "2-digit", month: "2-digit", hour: "2-digit", minute: "2-digit" });
}

export function Timeline({ items, limit, footer, emptyLabel = "Nada registrado ainda.", className }: TimelineProps) {
    const lista = limit ? items.slice(0, limit) : items;

    if (lista.length === 0) return <p className={cx("text-sm text-tertiary", className)}>{emptyLabel}</p>;

    return (
        <div className={cx("flex flex-col", className)}>
            <ol className="flex flex-col">
                {lista.map((item, i) => {
                    const Icone = ICONES[item.tipo] ?? ClipboardCheck;
                    const ultimo = i === lista.length - 1;
                    return (
                        <li key={item.id} className="flex gap-3">
                            <div className="flex flex-col items-center">
                                <span className={cx("flex size-8 shrink-0 items-center justify-center rounded-full", TONS[item.tipo] ?? TONS.status)}>
                                    <Icone className="size-4" />
                                </span>
                                {!ultimo && <span className="w-0.5 flex-1 bg-tertiary" />}
                            </div>
                            <div className={cx("flex min-w-0 flex-1 flex-col gap-0.5 pb-4", ultimo && "pb-0")}>
                                <div className="flex flex-wrap items-baseline gap-x-2">
                                    <span className="text-sm font-semibold text-primary">{item.titulo}</span>
                                    <span className="text-xs text-quaternary tabular-nums">{quando(item.em)}</span>
                                </div>
                                {item.descricao && <p className="text-sm break-words whitespace-pre-wrap text-tertiary">{item.descricao}</p>}
                                <div className="flex flex-wrap items-center gap-2">
                                    {item.autor && <span className="text-xs text-quaternary">{item.autor.nome}</span>}
                                    {item.estadoRotulo && (
                                        <span className="rounded-full bg-secondary px-2 py-0.5 text-xs text-secondary">{item.estadoRotulo}</span>
                                    )}
                                </div>
                                {item.anexoUrl && (
                                    <a href={item.anexoUrl} target="_blank" rel="noreferrer" className="mt-1 w-fit">
                                        <img src={item.anexoUrl} alt="" loading="lazy" className="h-20 rounded-lg object-cover" />
                                    </a>
                                )}
                            </div>
                        </li>
                    );
                })}
            </ol>
            {footer && <div className="mt-3">{footer}</div>}
        </div>
    );
}
