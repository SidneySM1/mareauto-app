// "Agenda de hoje" no Início (TELAS §3.2): até 6 horários + "Ver agenda".
//
// A hora vem PRONTA do servidor (string "08:00") no fuso da oficina. Formatar aqui a partir de um
// instante UTC daria 05:00 no celular de quem viaja — e o horário da oficina não muda porque o dono
// está em outro estado.
//
// Card de grade: `h-full` no container e `mt-auto` no rodapé (CONTEXTO §5.4).
import { ArrowRight, Calendar } from "@untitledui/icons";
import { Link } from "react-router";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { EmptyState } from "@/components/shared/empty-state";
import { PlateBadge } from "@/components/shared/plate-badge";
import type { AgendaDeHojeItem } from "@/lib/api/relatorios";
import { cx } from "@/utils/cx";

export interface AgendaTodayProps {
    itens: AgendaDeHojeItem[];
    /** Total do dia (pode ser maior que `itens`, que vem cortado pelo servidor). */
    total: number;
    /** Título alternativo ("Meus agendamentos" para o mecânico). */
    titulo?: string;
    aviso?: string | null;
    className?: string;
}

/** Cor do chip por situação do agendamento — "Chegou" é a que muda o trabalho da recepção. */
const COR_DA_SITUACAO: Record<string, "gray" | "brand" | "success" | "warning"> = {
    Scheduled: "gray",
    Confirmed: "brand",
    Arrived: "success",
};

export function AgendaToday({ itens, total, titulo = "Agenda de hoje", aviso, className }: AgendaTodayProps) {
    const restantes = total - itens.length;

    return (
        <section
            aria-labelledby="agenda-hoje-titulo"
            className={cx("flex h-full flex-col rounded-xl bg-primary shadow-xs ring-1 ring-secondary ring-inset", className)}
        >
            <header className="flex items-center justify-between gap-3 border-b border-secondary px-4 py-3">
                <h2 id="agenda-hoje-titulo" className="text-md font-semibold text-primary">
                    {titulo}
                </h2>
                {total > 0 && <span className="text-sm text-tertiary tabular-nums">{total}</span>}
            </header>

            {aviso ? (
                <EmptyState compact title="Não deu para calcular" description={aviso} illustration={false} />
            ) : itens.length === 0 ? (
                <EmptyState
                    compact
                    icon={Calendar}
                    title="Nada marcado para hoje"
                    description="Quando alguém agendar, aparece aqui com hora, cliente e veículo."
                    secondary={{ label: "Abrir agenda", href: "/agenda" }}
                />
            ) : (
                <ul className="flex flex-1 flex-col divide-y divide-secondary">
                    {itens.map((item) => (
                        // `key` é o id do agendamento: a lista reordena por hora quando alguém remarca.
                        <li key={item.id}>
                            <Link
                                to={item.osId ? `/os/${item.osId}` : "/agenda"}
                                className="flex min-h-14 items-center gap-3 px-4 py-2.5 outline-focus-ring transition hover:bg-primary_hover focus-visible:outline-2 focus-visible:-outline-offset-2"
                            >
                                <span className="w-12 shrink-0 text-sm font-semibold text-primary tabular-nums">{item.hora}</span>
                                <span className="min-w-0 flex-1">
                                    <span className="block truncate text-sm font-medium text-primary">{item.cliente}</span>
                                    <span className="flex min-w-0 items-center gap-1.5 text-xs text-tertiary">
                                        {item.placa && <PlateBadge plate={item.placa} size="sm" />}
                                        <span className="truncate">{item.veiculo ?? item.motivo}</span>
                                    </span>
                                </span>
                                <Badge size="sm" color={COR_DA_SITUACAO[item.status] ?? "gray"}>
                                    {item.statusRotulo}
                                </Badge>
                            </Link>
                        </li>
                    ))}
                </ul>
            )}

            <footer className="mt-auto border-t border-secondary px-4 py-3">
                <Button color="link-color" size="md" href="/agenda" iconTrailing={ArrowRight} className="min-h-11">
                    {restantes > 0 ? `Ver agenda (+${restantes})` : "Ver agenda"}
                </Button>
            </footer>
        </section>
    );
}
