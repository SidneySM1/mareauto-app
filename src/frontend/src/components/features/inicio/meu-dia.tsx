// "Meu dia" (TELAS §3.2, Mecânico/Auxiliar): os carros DELE, na ordem em que ele pega o próximo.
//
// A ordem vem do servidor (em execução → cliente esperando → prazo) e a tela não reordena: o
// mecânico aprende que o primeiro card é o próximo serviço, e isso só funciona se a ordem for
// sempre a mesma regra.
//
// É o mesmo conteúdo dos cards de `/patio`, recortado para ele — mas o componente é daqui, e não
// importado do módulo `execucao`: o Início não pode depender de outro módulo para a primeira tela
// subir (PLANO §3). O botão "Abrir no pátio" leva para a tela que tem as ações de verdade.
import { ArrowRight, Clock, Package, Tool02, User01 } from "@untitledui/icons";
import { Link } from "react-router";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { EmptyState } from "@/components/shared/empty-state";
import { PlateBadge } from "@/components/shared/plate-badge";
import type { CardDoMeuDia } from "@/lib/api/relatorios";
import { SERVICE_ORDER_STATUS_COLORS } from "@/lib/labels/base";
import { cx } from "@/utils/cx";

export interface MeuDiaProps {
    cards: CardDoMeuDia[];
    aviso?: string | null;
    className?: string;
}

/** "hoje 18:00", "atrasada" — o prazo em uma palavra, no fuso de quem lê. */
function prazoCurto(iso: string | null, atrasada: boolean): string | null {
    if (!iso) return null;
    const quando = new Date(iso);
    if (Number.isNaN(quando.getTime())) return null;
    const hora = quando.toLocaleTimeString("pt-BR", { hour: "2-digit", minute: "2-digit" });
    if (atrasada) return `venceu ${quando.toLocaleDateString("pt-BR", { day: "2-digit", month: "2-digit" })} ${hora}`;
    const hoje = new Date();
    const mesmoDia = quando.toDateString() === hoje.toDateString();
    return mesmoDia ? `hoje ${hora}` : `${quando.toLocaleDateString("pt-BR", { day: "2-digit", month: "2-digit" })} ${hora}`;
}

export function MeuDia({ cards, aviso, className }: MeuDiaProps) {
    if (aviso) {
        return (
            <section className={cx("rounded-xl bg-primary shadow-xs ring-1 ring-secondary ring-inset", className)}>
                <EmptyState compact title="Não deu para calcular" description={aviso} illustration={false} />
            </section>
        );
    }

    if (cards.length === 0) {
        return (
            <section className={cx("rounded-xl bg-primary shadow-xs ring-1 ring-secondary ring-inset", className)}>
                <EmptyState
                    icon={Tool02}
                    title="Nenhum carro seu no pátio"
                    description="Quando a recepção atribuir uma OS a você, ela aparece aqui."
                    secondary={{ label: "Ver o pátio", href: "/patio" }}
                />
            </section>
        );
    }

    return (
        <ul className={cx("grid gap-3 sm:grid-cols-2", className)}>
            {cards.map((card) => (
                // `key` é o id da OS: a lista reordena quando um serviço começa ou o cliente chega.
                <li key={card.id} className="flex">
                    {/* Card de grade: `h-full` aqui e `mt-auto` no rodapé (CONTEXTO §5.4), senão os
                        botões ficam em escada quando a queixa tem uma linha a mais. */}
                    <article className="flex h-full w-full flex-col gap-3 rounded-xl bg-primary p-4 shadow-xs ring-1 ring-secondary ring-inset">
                        <header className="flex items-start justify-between gap-2">
                            <div className="flex min-w-0 flex-col gap-1">
                                <div className="flex items-center gap-2">
                                    {card.placa && <PlateBadge plate={card.placa} size="sm" />}
                                    <span className="truncate text-sm font-semibold text-primary">{card.veiculo ?? `OS #${card.numero}`}</span>
                                </div>
                                <span className="flex items-center gap-1 truncate text-xs text-tertiary">
                                    <User01 className="size-3.5 shrink-0" aria-hidden="true" />
                                    {card.cliente}
                                </span>
                            </div>
                            <Badge size="sm" color={SERVICE_ORDER_STATUS_COLORS[card.status]}>
                                {card.statusRotulo}
                            </Badge>
                        </header>

                        <p className="line-clamp-2 text-sm text-secondary">{card.queixa}</p>

                        <div className="flex flex-wrap items-center gap-2">
                            {card.clienteAguardando && (
                                <Badge size="sm" color="warning">
                                    Cliente aguardando
                                </Badge>
                            )}
                            {card.pedidosDePecaAbertos > 0 && (
                                <span className="flex items-center gap-1 text-xs text-tertiary">
                                    <Package className="size-3.5" aria-hidden="true" />
                                    {card.pedidosDePecaAbertos} peça{card.pedidosDePecaAbertos > 1 ? "s" : ""}
                                </span>
                            )}
                            {prazoCurto(card.prazo, card.atrasada) && (
                                <span className={cx("flex items-center gap-1 text-xs", card.atrasada ? "font-medium text-error-primary" : "text-tertiary")}>
                                    <Clock className="size-3.5" aria-hidden="true" />
                                    {prazoCurto(card.prazo, card.atrasada)}
                                </span>
                            )}
                        </div>

                        <footer className="mt-auto flex gap-2">
                            <Button color="primary" size="md" href="/patio" className="min-h-11 flex-1">
                                Abrir no pátio
                            </Button>
                            <Button
                                color="secondary"
                                size="md"
                                href={`/os/${card.id}`}
                                iconTrailing={ArrowRight}
                                className="min-h-11"
                                aria-label={`Abrir a OS ${card.numero}`}
                            >
                                #{card.numero}
                            </Button>
                        </footer>
                    </article>
                </li>
            ))}
            <li className="sm:col-span-2">
                <Link to="/patio" className="flex min-h-11 items-center justify-center text-sm font-semibold text-brand-secondary">
                    Ver o pátio inteiro
                </Link>
            </li>
        </ul>
    );
}
