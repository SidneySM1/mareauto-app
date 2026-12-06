// Lista do dia (TELAS §3.12, 390 px): cards por horário, com as ações do card logo abaixo —
// "Chegou", "Confirmar", "Não compareceu", "Remarcar", "Cancelar". No celular o dedo é grosso e a
// tela é curta, então a lista vence a grade: nada de rolagem em duas direções.
import { AlertTriangle, Calendar, CheckCircle, LogIn01, SlashCircle01, XCircle } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { AppointmentCard } from "@/components/features/agenda/appointment-card";
import { EmptyState } from "@/components/shared/empty-state";
import type { Agendamento, BloqueioDaAgenda, DiaDaAgenda } from "@/lib/api/agenda";
import { longDateLabel, workingHoursLabel } from "@/lib/labels/agenda";
import { cx } from "@/utils/cx";

export interface DayListProps {
    dia: DiaDaAgenda;
    onSelecionar: (agendamento: Agendamento) => void;
    onNovo?: () => void;
    /** Ações do card; cada uma recebe o agendamento. Ausente = card só abre o detalhe. */
    acoes?: {
        chegou?: (a: Agendamento) => void;
        confirmar?: (a: Agendamento) => void;
        naoCompareceu?: (a: Agendamento) => void;
        remarcar?: (a: Agendamento) => void;
        cancelar?: (a: Agendamento) => void;
    };
    /** Desabilita os botões enquanto uma mutação está em voo. */
    salvando?: boolean;
    className?: string;
}

export function DayList({ dia, onSelecionar, onNovo, acoes, salvando, className }: DayListProps) {
    const abertos = dia.agendamentos;

    return (
        <div className={cx("flex flex-col gap-3", className)}>
            <header className="flex flex-wrap items-baseline justify-between gap-2">
                <h2 className="text-md font-semibold text-primary">{longDateLabel(dia.data)}</h2>
                <p className="text-sm text-tertiary">
                    {workingHoursLabel(dia.horario.abre, dia.horario.fecha, dia.horario.fechado)}
                    {dia.horario.almocoInicio && dia.horario.almocoFim
                        ? ` · almoço ${dia.horario.almocoInicio}–${dia.horario.almocoFim}`
                        : ""}
                </p>
            </header>

            {dia.bloqueios.length > 0 && (
                <ul className="flex flex-col gap-2">
                    {dia.bloqueios.map((b) => (
                        <li key={`${b.id}-${b.inicio}`}>
                            <BloqueioLinha bloqueio={b} />
                        </li>
                    ))}
                </ul>
            )}

            {abertos.length === 0 ? (
                <EmptyState
                    compact
                    icon={Calendar}
                    title="Nenhum agendamento neste dia"
                    description="Marque um horário ou escolha outro dia nos chips acima."
                    action={onNovo ? { label: "Agendar", onClick: onNovo } : undefined}
                />
            ) : (
                <ul className="flex flex-col gap-3">
                    {abertos.map((a) => (
                        <li key={a.id} className="flex flex-col gap-2 rounded-xl border border-secondary bg-primary p-1">
                            <AppointmentCard agendamento={a} onClick={onSelecionar} className="border-0" />
                            {acoes && <AcoesDoCard agendamento={a} acoes={acoes} salvando={salvando} />}
                        </li>
                    ))}
                </ul>
            )}
        </div>
    );
}

function BloqueioLinha({ bloqueio }: { bloqueio: BloqueioDaAgenda }) {
    const alvo = bloqueio.oficinaToda
        ? "Oficina toda"
        : (bloqueio.baiaNome ?? bloqueio.mecanicoNome ?? "Recurso");

    return (
        <div className="flex items-start gap-2 rounded-lg border border-secondary bg-secondary px-3 py-2">
            <SlashCircle01 className="mt-0.5 size-4 shrink-0 text-fg-quaternary" />
            <div className="min-w-0">
                <p className="truncate text-sm font-medium text-primary">{bloqueio.motivo}</p>
                <p className="text-xs text-tertiary">
                    {bloqueio.inicio}–{bloqueio.fim} · {alvo}
                    {bloqueio.recorrente ? " · repete" : ""}
                </p>
            </div>
        </div>
    );
}

function AcoesDoCard({
    agendamento: a,
    acoes,
    salvando,
}: {
    agendamento: Agendamento;
    acoes: NonNullable<DayListProps["acoes"]>;
    salvando?: boolean;
}) {
    const encerrado = a.status === "Cancelled" || a.status === "NoShow" || a.status === "Arrived";
    if (encerrado) {
        return (
            <p className="px-2 pb-1 text-xs text-tertiary">
                {a.status === "Arrived"
                    ? a.osNumero !== null
                        ? `Cliente recebido na OS #${a.osNumero}.`
                        : "Cliente recebido."
                    : a.motivoCancelamento
                      ? `Encerrado: ${a.motivoCancelamento}.`
                      : "Encerrado."}
            </p>
        );
    }

    return (
        // Alvos ≥ 44 px: no pátio o toque é com a luva.
        <div className="flex flex-wrap gap-2 px-1 pb-1">
            {acoes.chegou && a.podeDarEntrada && (
                <Button size="sm" color="primary" iconLeading={LogIn01} isDisabled={salvando} onClick={() => acoes.chegou!(a)}>
                    Chegou
                </Button>
            )}
            {acoes.confirmar && a.status === "Scheduled" && (
                <Button size="sm" color="secondary" iconLeading={CheckCircle} isDisabled={salvando} onClick={() => acoes.confirmar!(a)}>
                    Confirmar
                </Button>
            )}
            {acoes.remarcar && (
                <Button size="sm" color="secondary" iconLeading={Calendar} isDisabled={salvando} onClick={() => acoes.remarcar!(a)}>
                    Remarcar
                </Button>
            )}
            {acoes.naoCompareceu && (
                <Button
                    size="sm"
                    color="tertiary"
                    iconLeading={AlertTriangle}
                    isDisabled={salvando}
                    onClick={() => acoes.naoCompareceu!(a)}
                >
                    Não compareceu
                </Button>
            )}
            {acoes.cancelar && (
                <Button size="sm" color="link-destructive" iconLeading={XCircle} isDisabled={salvando} onClick={() => acoes.cancelar!(a)}>
                    Cancelar
                </Button>
            )}
        </div>
    );
}
