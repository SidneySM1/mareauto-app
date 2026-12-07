// /agenda (TELAS §3.12). Desktop: grade da semana (ou do dia por baia/mecânico) com linhas de 30
// min. Celular: chips de data + lista do dia, porque rolar em duas direções com a mão suja não
// funciona.
//
// O período, o modo e o recurso vivem na URL (?de=&modo=&recurso=&mecanicoId=) para o link ser
// compartilhável ("abre a agenda de sábado na rampa 2") e o voltar do navegador fazer sentido.
import { useCallback, useEffect, useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft, ArrowRight, Calendar, Plus, SlashCircle01 } from "@untitledui/icons";
import { useNavigate, useSearchParams } from "react-router";
import { ButtonGroup, ButtonGroupItem } from "@/components/base/button-group/button-group";
import { Button } from "@/components/base/buttons/button";
import { Select } from "@/components/base/select/select";
import { AppointmentSlideout } from "@/components/features/agenda/appointment-slideout";
import { BlockSheet } from "@/components/features/agenda/block-sheet";
import { DayList } from "@/components/features/agenda/day-list";
import { LinkPublicoAtalho } from "@/components/features/agenda/link-publico-panel";
import { type ModoDaAgenda, type RecursoDaAgenda, WeekView } from "@/components/features/agenda/week-view";
import { ChipGroup } from "@/components/shared/chip-group";
import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { errorMessage } from "@/lib/api";
import { type Agendamento, agendaApi, agendaKeys } from "@/lib/api/agenda";
import { useAuth } from "@/lib/auth";
import { dateLabel, longDateLabel, weekdayShortLabel } from "@/lib/labels/agenda";
import { notify } from "@/lib/notify";

const pad = (n: number) => String(n).padStart(2, "0");
const iso = (d: Date) => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
const daISO = (s: string) => {
    const [a, m, d] = s.split("-").map(Number);
    return new Date(a || 2026, (m || 1) - 1, d || 1);
};
const somarDias = (s: string, dias: number) => {
    const d = daISO(s);
    d.setDate(d.getDate() + dias);
    return iso(d);
};
/** Domingo da semana da data (a grade da semana começa no domingo, como o calendário brasileiro). */
const domingoDa = (s: string) => somarDias(s, -daISO(s).getDay());

export default function AgendaPage() {
    const { tenant, can } = useAuth();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const [searchParams, setSearchParams] = useSearchParams();

    const hoje = iso(new Date());
    const modo: ModoDaAgenda = searchParams.get("modo") === "dia" ? "dia" : "semana";
    const recurso: RecursoDaAgenda = searchParams.get("recurso") === "mecanico" ? "mecanico" : "baia";
    const dia = searchParams.get("de") ?? hoje;
    const mecanicoFiltro = searchParams.get("mecanicoId") ?? "";

    const podeEditar = can("agenda.editar");
    const podeDarEntrada = can("os.criar");

    const [slideoutAberto, setSlideoutAberto] = useState(false);
    const [emEdicao, setEmEdicao] = useState<Agendamento | null>(null);
    const [inicial, setInicial] = useState<{ data?: string; inicio?: string; baiaId?: string; mecanicoId?: string }>({});
    const [bloqueioAberto, setBloqueioAberto] = useState(false);

    const atualizarUrl = useCallback(
        (mudancas: Record<string, string | null>) => {
            const proximo = new URLSearchParams(searchParams);
            for (const [chave, valor] of Object.entries(mudancas)) {
                if (valor === null || valor === "") proximo.delete(chave);
                else proximo.set(chave, valor);
            }
            setSearchParams(proximo, { replace: true });
        },
        [searchParams, setSearchParams],
    );

    // No celular a visão é sempre o dia: a semana vira o seletor de dia (TELAS §3.12, 390 px).
    const de = modo === "semana" ? domingoDa(dia) : dia;
    const ate = modo === "semana" ? somarDias(de, 6) : dia;

    const params = useMemo(() => ({ de, ate, recurso, mecanicoId: mecanicoFiltro || undefined }), [de, ate, recurso, mecanicoFiltro]);

    const opcoes = useQuery({
        queryKey: agendaKeys.opcoes(tenant?.id),
        queryFn: () => agendaApi.opcoes(),
        enabled: !!tenant?.id,
        staleTime: 5 * 60_000,
    });

    const agenda = useQuery({
        queryKey: agendaKeys.periodo(tenant?.id, params),
        queryFn: () => agendaApi.periodo(params),
        enabled: !!tenant?.id,
        staleTime: 15_000,
    });

    // Chips do celular: os 7 dias da semana do dia escolhido, com a contagem de cada um.
    const semana = useQuery({
        queryKey: agendaKeys.periodo(tenant?.id, { de: domingoDa(dia), ate: somarDias(domingoDa(dia), 6), chips: true }),
        queryFn: () => agendaApi.periodo({ de: domingoDa(dia), ate: somarDias(domingoDa(dia), 6) }),
        enabled: !!tenant?.id,
        staleTime: 60_000,
    });

    // Atalhos do desktop (TELAS §3.12): T = hoje, ←/→ = dia ou semana.
    useEffect(() => {
        const alvoEhCampo = (el: EventTarget | null) =>
            el instanceof HTMLElement && (el.tagName === "INPUT" || el.tagName === "TEXTAREA" || el.isContentEditable);

        function aoTeclar(e: KeyboardEvent) {
            if (e.ctrlKey || e.metaKey || e.altKey || alvoEhCampo(e.target)) return;
            if (e.key === "t" || e.key === "T") atualizarUrl({ de: hoje });
            else if (e.key === "ArrowLeft") atualizarUrl({ de: somarDias(dia, modo === "semana" ? -7 : -1) });
            else if (e.key === "ArrowRight") atualizarUrl({ de: somarDias(dia, modo === "semana" ? 7 : 1) });
        }
        window.addEventListener("keydown", aoTeclar);
        return () => window.removeEventListener("keydown", aoTeclar);
    }, [atualizarUrl, dia, hoje, modo]);

    const acao = useMutation({
        mutationFn: ({ tipo, agendamento }: { tipo: "chegou" | "confirmar" | "naoCompareceu" | "cancelar"; agendamento: Agendamento }) => {
            if (tipo === "chegou") return agendaApi.chegou(agendamento.id);
            if (tipo === "confirmar") return agendaApi.confirmar(agendamento.id);
            if (tipo === "naoCompareceu") return agendaApi.naoCompareceu(agendamento.id);
            return agendaApi.cancelar(agendamento.id, "cliente_desistiu");
        },
        onSuccess: (resultado, { tipo }) => {
            queryClient.invalidateQueries({ queryKey: agendaKeys.todos(tenant?.id) });

            if (tipo === "chegou") {
                // Sem OS: o wizard de Nova entrada cria tudo em CheckedIn (T03) já pré-preenchido.
                if (resultado.wizardUrl) {
                    notify.success("Cliente chegou", "Abrindo a nova entrada com os dados do agendamento.");
                    navigate(resultado.wizardUrl);
                    return;
                }
                notify.success("Cliente chegou", resultado.osNumero !== null ? `OS #${resultado.osNumero} recebida.` : "OS recebida.");
                if (resultado.osId) navigate(`/os/${resultado.osId}`);
                return;
            }

            const mensagens = {
                confirmar: "Agendamento confirmado",
                naoCompareceu: "Marcado como não compareceu",
                cancelar: "Agendamento cancelado",
            } as const;
            notify.success(mensagens[tipo], resultado.avisos.join(" ") || undefined);
        },
        onError: (erro) => notify.warning("Não deu para concluir", errorMessage(erro)),
    });

    function abrirNovo(dados: { data?: string; inicio?: string; baiaId?: string; mecanicoId?: string } = {}) {
        setEmEdicao(null);
        setInicial({ data: dados.data ?? dia, inicio: dados.inicio, baiaId: dados.baiaId, mecanicoId: dados.mecanicoId });
        setSlideoutAberto(true);
    }

    function abrirEdicao(agendamento: Agendamento) {
        setEmEdicao(agendamento);
        setInicial({});
        setSlideoutAberto(true);
    }

    const diaAtual = agenda.data?.dias.find((d) => d.data === dia) ?? agenda.data?.dias[0] ?? null;
    const totalDoPeriodo = agenda.data?.dias.reduce((soma, d) => soma + d.agendamentos.length, 0) ?? 0;

    const chipsDeDia = (semana.data?.dias ?? []).map((d) => ({
        id: d.data,
        label: `${weekdayShortLabel(d.diaSemana)} ${dateLabel(d.data)}${d.agendamentos.length > 0 ? ` · ${d.agendamentos.length}` : ""}`,
    }));

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-wrap items-start justify-between gap-3">
                <div className="flex min-w-0 flex-col gap-1">
                    <h1 className="text-display-xs font-semibold text-primary">Agenda</h1>
                    <p className="text-md text-tertiary">
                        {modo === "semana" ? `Semana de ${dateLabel(de)} a ${dateLabel(ate, true)}` : longDateLabel(dia)}
                        {totalDoPeriodo > 0 ? ` · ${totalDoPeriodo} agendamento${totalDoPeriodo > 1 ? "s" : ""}` : ""}
                    </p>
                </div>
                {/* Atalho para a seção do link público (AGE-06): é na Agenda que o dono pensa nisso. */}
                {can("configuracoes.editar") && <LinkPublicoAtalho />}
            </header>

            {/* ── Barra de ferramentas ───────────────────────────────── */}
            <div className="flex flex-col gap-3">
                <div className="flex flex-wrap items-center gap-2">
                    <Button
                        size="md"
                        color="secondary"
                        iconLeading={ArrowLeft}
                        aria-label={modo === "semana" ? "Semana anterior" : "Dia anterior"}
                        onClick={() => atualizarUrl({ de: somarDias(dia, modo === "semana" ? -7 : -1) })}
                    />
                    <Button size="md" color="secondary" onClick={() => atualizarUrl({ de: hoje })}>
                        Hoje
                    </Button>
                    <Button
                        size="md"
                        color="secondary"
                        iconLeading={ArrowRight}
                        aria-label={modo === "semana" ? "Próxima semana" : "Próximo dia"}
                        onClick={() => atualizarUrl({ de: somarDias(dia, modo === "semana" ? 7 : 1) })}
                    />

                    <div className="ml-auto flex flex-wrap items-center gap-2">
                        {podeEditar && (
                            <Button size="md" color="secondary" iconLeading={SlashCircle01} onClick={() => setBloqueioAberto(true)}>
                                Bloquear
                            </Button>
                        )}
                        {podeEditar && (
                            <Button size="md" iconLeading={Plus} onClick={() => abrirNovo()}>
                                Agendar
                            </Button>
                        )}
                    </div>
                </div>

                {/* Modo e recurso: só no desktop, porque no celular a visão é sempre a lista do dia. */}
                <div className="hidden flex-wrap items-center gap-3 lg:flex">
                    <ButtonGroup
                        selectedKeys={[modo]}
                        onSelectionChange={(keys) => {
                            const escolhido = [...keys][0];
                            if (escolhido) atualizarUrl({ modo: String(escolhido) });
                        }}
                    >
                        <ButtonGroupItem id="dia">Dia</ButtonGroupItem>
                        <ButtonGroupItem id="semana">Semana</ButtonGroupItem>
                    </ButtonGroup>

                    {modo === "dia" && (
                        <ButtonGroup
                            selectedKeys={[recurso]}
                            onSelectionChange={(keys) => {
                                const escolhido = [...keys][0];
                                if (escolhido) atualizarUrl({ recurso: String(escolhido) });
                            }}
                        >
                            <ButtonGroupItem id="baia">Por baia</ButtonGroupItem>
                            <ButtonGroupItem id="mecanico">Por mecânico</ButtonGroupItem>
                        </ButtonGroup>
                    )}

                    <Select
                        size="sm"
                        hideLabel
                        label="Filtrar por mecânico"
                        placeholder="Todos os mecânicos"
                        className="w-56"
                        value={mecanicoFiltro || "__todos__"}
                        onChange={(v) => atualizarUrl({ mecanicoId: v === "__todos__" ? null : v })}
                        options={[
                            { id: "__todos__", label: "Todos os mecânicos" },
                            ...(opcoes.data?.mecanicos ?? []).map((m) => ({ id: m.id, label: m.nome })),
                        ]}
                    />
                </div>

                {/* Chips de dia: o seletor do celular (e um atalho útil no desktop). */}
                {chipsDeDia.length > 0 && (
                    <ChipGroup
                        aria-label="Dia da agenda"
                        allowEmpty={false}
                        scroll
                        size="sm"
                        value={dia}
                        onChange={(v) => v && atualizarUrl({ de: v })}
                        options={chipsDeDia}
                    />
                )}
            </div>

            {/* ── Conteúdo ───────────────────────────────────────────── */}
            {agenda.isPending ? (
                <SkeletonList count={4} />
            ) : agenda.isError ? (
                <ErrorState onRetry={() => agenda.refetch()} />
            ) : (
                <>
                    {/* Desktop: grade */}
                    <div className="hidden lg:block">
                        {totalDoPeriodo === 0 && modo === "semana" ? (
                            <EmptyState
                                icon={Calendar}
                                title="Nenhum agendamento nesta semana"
                                description="Marque um horário ou veja outra semana nas setas acima."
                                action={podeEditar ? { label: "Agendar", onClick: () => abrirNovo(), icon: Plus } : undefined}
                            />
                        ) : (
                            <WeekView
                                dias={modo === "semana" ? (agenda.data?.dias ?? []) : diaAtual ? [diaAtual] : []}
                                modo={modo}
                                recurso={recurso}
                                baias={agenda.data?.baias ?? []}
                                mecanicos={agenda.data?.mecanicos ?? []}
                                passoMinutos={opcoes.data?.passoMinutos ?? 30}
                                onSelecionar={abrirEdicao}
                                onNovo={abrirNovo}
                                podeEditar={podeEditar}
                            />
                        )}
                    </div>

                    {/* Celular: lista do dia */}
                    <div className="lg:hidden">
                        {diaAtual ? (
                            <DayList
                                dia={diaAtual}
                                onSelecionar={abrirEdicao}
                                onNovo={podeEditar ? () => abrirNovo() : undefined}
                                salvando={acao.isPending}
                                acoes={{
                                    chegou: podeDarEntrada ? (a) => acao.mutate({ tipo: "chegou", agendamento: a }) : undefined,
                                    confirmar: podeEditar ? (a) => acao.mutate({ tipo: "confirmar", agendamento: a }) : undefined,
                                    naoCompareceu: podeEditar ? (a) => acao.mutate({ tipo: "naoCompareceu", agendamento: a }) : undefined,
                                    remarcar: podeEditar ? abrirEdicao : undefined,
                                    cancelar: podeEditar ? (a) => acao.mutate({ tipo: "cancelar", agendamento: a }) : undefined,
                                }}
                            />
                        ) : (
                            <EmptyState
                                icon={Calendar}
                                title="Nenhum agendamento neste dia"
                                description="Escolha outro dia nos chips acima."
                                action={podeEditar ? { label: "Agendar", onClick: () => abrirNovo(), icon: Plus } : undefined}
                            />
                        )}
                    </div>
                </>
            )}

            {opcoes.data?.osDisponivel === false && (
                <p className="rounded-lg border border-secondary bg-secondary px-3 py-2 text-sm text-tertiary">
                    O módulo de ordens de serviço ainda não está ligado: por enquanto, marque horários só com nome e telefone e dê entrada quando o cliente
                    chegar.
                </p>
            )}

            <AppointmentSlideout open={slideoutAberto} onClose={() => setSlideoutAberto(false)} opcoes={opcoes.data} agendamento={emEdicao} inicial={inicial} />

            <BlockSheet open={bloqueioAberto} onClose={() => setBloqueioAberto(false)} opcoes={opcoes.data} dataInicial={dia} />
        </div>
    );
}
