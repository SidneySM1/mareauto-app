// Grade da agenda no desktop (TELAS §3.12): linhas de 30 min, horário de funcionamento sombreado,
// bloqueios hachurados e cards posicionados pela hora.
//
// Duas montagens com a MESMA grade, porque o que muda é só o que vira coluna:
//   · "semana" → uma coluna por dia (os 7 dias do período);
//   · "dia"    → uma coluna por recurso (baias ou mecânicos) do dia escolhido.
//
// Clicar num vago abre o agendamento já com dia/hora/recurso; clicar num card abre o detalhe.
// Arrastar para reagendar NÃO está aqui (ver relatório): o reagendamento é pelo slideout, que
// confirma o conflito com o aviso amarelo em vez de mover o card em silêncio.
import { useMemo } from "react";
import { Plus } from "@untitledui/icons";
import { AppointmentCard } from "@/components/features/agenda/appointment-card";
import type { Agendamento, BloqueioDaAgenda, DiaDaAgenda, RecursoResumo } from "@/lib/api/agenda";
import { longDateLabel, weekdayShortLabel } from "@/lib/labels/agenda";
import { cx } from "@/utils/cx";

export type ModoDaAgenda = "semana" | "dia";
export type RecursoDaAgenda = "baia" | "mecanico";

export interface WeekViewProps {
    dias: DiaDaAgenda[];
    modo: ModoDaAgenda;
    recurso: RecursoDaAgenda;
    baias: RecursoResumo[];
    mecanicos: RecursoResumo[];
    passoMinutos: number;
    onSelecionar: (agendamento: Agendamento) => void;
    /** Clique num horário vago: já entrega dia, hora e o recurso da coluna. */
    onNovo?: (dados: { data: string; inicio: string; baiaId?: string; mecanicoId?: string }) => void;
    podeEditar?: boolean;
    className?: string;
}

/** Altura de cada faixa de 30 min, em px. Dá 20 faixas visíveis sem rolar em 1280×800. */
const ALTURA_DA_FAIXA = 40;

const minutosDe = (hora: string) => {
    const [h, m] = hora.split(":").map(Number);
    return (h || 0) * 60 + (m || 0);
};

const horaDe = (minutos: number) => `${String(Math.floor(minutos / 60)).padStart(2, "0")}:${String(minutos % 60).padStart(2, "0")}`;

/** Coluna da grade: um dia (modo semana) ou um recurso dentro de um dia (modo dia). */
interface Coluna {
    chave: string;
    titulo: string;
    subtitulo?: string;
    dia: DiaDaAgenda;
    agendamentos: Agendamento[];
    bloqueios: BloqueioDaAgenda[];
    baiaId?: string;
    mecanicoId?: string;
}

export function WeekView({
    dias,
    modo,
    recurso,
    baias,
    mecanicos,
    passoMinutos,
    onSelecionar,
    onNovo,
    podeEditar,
    className,
}: WeekViewProps) {
    const passo = passoMinutos > 0 ? passoMinutos : 30;

    // A janela da grade cobre o horário de funcionamento de todos os dias mostrados, mais qualquer
    // agendamento que caia fora dele (sobre-reserva fora do expediente existe e não pode desaparecer).
    const { inicio, fim } = useMemo(() => {
        let min = 24 * 60;
        let max = 0;
        for (const dia of dias) {
            if (dia.horario.abre) min = Math.min(min, minutosDe(dia.horario.abre));
            if (dia.horario.fecha) max = Math.max(max, minutosDe(dia.horario.fecha));
            for (const a of dia.agendamentos) {
                min = Math.min(min, minutosDe(a.inicio));
                max = Math.max(max, minutosDe(a.fim));
            }
            for (const b of dia.bloqueios) {
                min = Math.min(min, minutosDe(b.inicio));
                max = Math.max(max, minutosDe(b.fim));
            }
        }
        if (min >= max) return { inicio: 8 * 60, fim: 18 * 60 };
        return { inicio: Math.floor(min / passo) * passo, fim: Math.ceil(max / passo) * passo };
    }, [dias, passo]);

    const faixas = useMemo(() => {
        const lista: number[] = [];
        for (let m = inicio; m < fim; m += passo) lista.push(m);
        return lista;
    }, [inicio, fim, passo]);

    const colunas = useMemo<Coluna[]>(() => {
        if (modo === "semana") {
            return dias.map((dia) => ({
                chave: dia.data,
                titulo: weekdayShortLabel(dia.diaSemana),
                subtitulo: longDateLabel(dia.data).split(", ")[1],
                dia,
                agendamentos: dia.agendamentos,
                bloqueios: dia.bloqueios,
            }));
        }

        const dia = dias[0];
        if (!dia) return [];
        const recursos = recurso === "baia" ? baias : mecanicos;

        const porRecurso: Coluna[] = recursos.map((r) => ({
            chave: r.id,
            titulo: r.nome,
            subtitulo: r.tipoRotulo ?? undefined,
            dia,
            agendamentos: dia.agendamentos.filter((a) => (recurso === "baia" ? a.baia?.id : a.mecanico?.id) === r.id),
            bloqueios: dia.bloqueios.filter(
                (b) => b.oficinaToda || (recurso === "baia" ? b.baiaId : b.mecanicoId) === r.id,
            ),
            baiaId: recurso === "baia" ? r.id : undefined,
            mecanicoId: recurso === "mecanico" ? r.id : undefined,
        }));

        // Coluna "Sem baia"/"Sem mecânico": o agendamento sem recurso não pode ficar invisível.
        const soltos = dia.agendamentos.filter((a) => !(recurso === "baia" ? a.baia : a.mecanico));
        if (soltos.length > 0) {
            porRecurso.push({
                chave: "sem-recurso",
                titulo: recurso === "baia" ? "Sem baia" : "Sem mecânico",
                dia,
                agendamentos: soltos,
                bloqueios: dia.bloqueios.filter((b) => b.oficinaToda),
            });
        }

        return porRecurso;
    }, [dias, modo, recurso, baias, mecanicos]);

    if (colunas.length === 0) {
        return (
            <p className="rounded-xl border border-secondary bg-secondary p-6 text-center text-sm text-tertiary">
                Cadastre baias em Configurações para ver a agenda por recurso.
            </p>
        );
    }

    const alturaTotal = faixas.length * ALTURA_DA_FAIXA;

    return (
        <div className={cx("overflow-x-auto rounded-xl border border-secondary bg-primary", className)}>
            <div className="min-w-[640px]">
                {/* Cabeçalho das colunas */}
                <div
                    className="sticky top-0 z-10 grid border-b border-secondary bg-primary"
                    style={{ gridTemplateColumns: `64px repeat(${colunas.length}, minmax(0, 1fr))` }}
                >
                    <div aria-hidden="true" />
                    {colunas.map((c) => (
                        <div key={c.chave} className="border-l border-secondary px-2 py-2 text-center">
                            <p className="truncate text-sm font-semibold text-primary">{c.titulo}</p>
                            {c.subtitulo && <p className="truncate text-xs text-tertiary">{c.subtitulo}</p>}
                        </div>
                    ))}
                </div>

                {/* Corpo: coluna de horas + colunas de conteúdo */}
                <div
                    className="grid"
                    style={{ gridTemplateColumns: `64px repeat(${colunas.length}, minmax(0, 1fr))` }}
                >
                    <div className="relative" style={{ height: alturaTotal }}>
                        {faixas.map((m) => (
                            <div
                                key={m}
                                className="flex items-start justify-end border-t border-secondary pr-2 pt-0.5 text-xs text-quaternary"
                                style={{ height: ALTURA_DA_FAIXA }}
                            >
                                {m % 60 === 0 ? horaDe(m) : ""}
                            </div>
                        ))}
                    </div>

                    {colunas.map((coluna) => (
                        <ColunaDaGrade
                            key={coluna.chave}
                            coluna={coluna}
                            faixas={faixas}
                            passo={passo}
                            inicio={inicio}
                            alturaTotal={alturaTotal}
                            onSelecionar={onSelecionar}
                            onNovo={podeEditar ? onNovo : undefined}
                        />
                    ))}
                </div>
            </div>
        </div>
    );
}

interface ColunaProps {
    coluna: Coluna;
    faixas: number[];
    passo: number;
    inicio: number;
    alturaTotal: number;
    onSelecionar: (agendamento: Agendamento) => void;
    onNovo?: (dados: { data: string; inicio: string; baiaId?: string; mecanicoId?: string }) => void;
}

function ColunaDaGrade({ coluna, faixas, passo, inicio, alturaTotal, onSelecionar, onNovo }: ColunaProps) {
    const abre = coluna.dia.horario.abre ? minutosDe(coluna.dia.horario.abre) : null;
    const fecha = coluna.dia.horario.fecha ? minutosDe(coluna.dia.horario.fecha) : null;
    const almocoIni = coluna.dia.horario.almocoInicio ? minutosDe(coluna.dia.horario.almocoInicio) : null;
    const almocoFim = coluna.dia.horario.almocoFim ? minutosDe(coluna.dia.horario.almocoFim) : null;

    const foraDoExpediente = (m: number) =>
        coluna.dia.horario.fechado
        || abre === null
        || fecha === null
        || m < abre
        || m + passo > fecha
        || (almocoIni !== null && almocoFim !== null && m < almocoFim && almocoIni < m + passo);

    const pos = (minutos: number) => ((minutos - inicio) / passo) * ALTURA_DA_FAIXA;

    return (
        <div className="relative border-l border-secondary" style={{ height: alturaTotal }}>
            {/* Faixas: fundo do expediente + clique no vago */}
            {faixas.map((m) => {
                const fora = foraDoExpediente(m);
                return onNovo ? (
                    <button
                        key={m}
                        type="button"
                        onClick={() =>
                            onNovo({ data: coluna.dia.data, inicio: horaDe(m), baiaId: coluna.baiaId, mecanicoId: coluna.mecanicoId })
                        }
                        aria-label={`Agendar ${longDateLabel(coluna.dia.data)} às ${horaDe(m)}${coluna.baiaId || coluna.mecanicoId ? ` em ${coluna.titulo}` : ""}`}
                        className={cx(
                            "group flex w-full items-center justify-center border-t border-secondary",
                            "focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-focus-ring",
                            fora ? "bg-secondary_subtle hover:bg-secondary" : "hover:bg-brand-primary",
                        )}
                        style={{ height: ALTURA_DA_FAIXA }}
                    >
                        <Plus className="size-4 text-fg-brand-primary opacity-0 transition group-hover:opacity-100" />
                    </button>
                ) : (
                    <div
                        key={m}
                        className={cx("border-t border-secondary", fora && "bg-secondary_subtle")}
                        style={{ height: ALTURA_DA_FAIXA }}
                    />
                );
            })}

            {/* Bloqueios hachurados (TELAS §3.12) */}
            {coluna.bloqueios.map((b) => {
                const topo = pos(minutosDe(b.inicio));
                const altura = Math.max(ALTURA_DA_FAIXA / 2, pos(minutosDe(b.fim)) - topo);
                return (
                    <div
                        key={`${b.id}-${b.inicio}`}
                        title={`${b.motivo} (${b.inicio}–${b.fim})`}
                        className="pointer-events-none absolute inset-x-0.5 overflow-hidden rounded-md border border-secondary bg-secondary px-1 py-0.5"
                        style={{
                            top: topo,
                            height: altura,
                            backgroundImage:
                                "repeating-linear-gradient(45deg, transparent, transparent 4px, rgba(0,0,0,0.06) 4px, rgba(0,0,0,0.06) 8px)",
                        }}
                    >
                        <span className="truncate text-xs font-medium text-tertiary">{b.motivo}</span>
                    </div>
                );
            })}

            {/* Cards posicionados pela hora */}
            {coluna.agendamentos.map((a) => {
                const topo = pos(minutosDe(a.inicio));
                const altura = Math.max(ALTURA_DA_FAIXA, pos(minutosDe(a.fim)) - topo);
                return (
                    <div key={a.id} className="absolute inset-x-1" style={{ top: topo + 1, height: altura - 2 }}>
                        <AppointmentCard agendamento={a} onClick={onSelecionar} compact className="h-full" />
                    </div>
                );
            })}
        </div>
    );
}
