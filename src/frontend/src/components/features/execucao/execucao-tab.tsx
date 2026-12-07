// Aba "Execução" do detalhe da OS (TELAS §3.6; registrada em `pages/patio/routes.tsx` via
// `registerOsTab({ key: "execucao", label: "Execução", order: 30 })`).
//
// Recebe o id da OS pelos PARAMS da rota (`/os/:id`), não por props: é o contrato do registro de
// slots (`src/lib/os-extensions.ts`) — o módulo `os` não sabe que este componente existe.
//
// O que cabe aqui, na ordem em que o mecânico usa: cronômetro, itens do serviço, checklists, pedidos
// de peça, apontamentos. "Marcar pronto" fica no fim, com as pendências escritas ANTES de o botão ser
// tocado — descobrir pendência depois de apertar é o pior momento.
import { useMemo, useState } from "react";
import { useParams } from "react-router";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { AlertTriangle, CheckCircle, ClipboardCheck, Clock, Package, Plus } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { EtaSheet } from "@/components/features/execucao/eta-sheet";
import { PartRequestSheet } from "@/components/features/execucao/part-request-sheet";
import { PauseReasonSheet } from "@/components/features/execucao/pause-reason-sheet";
import { ChecklistForm } from "@/components/shared/checklist-form";
import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { SkeletonCard } from "@/components/shared/skeleton-card";
import { Stopwatch } from "@/components/shared/stopwatch";
import { ApiError, errorMessage } from "@/lib/api";
import {
    type ChecklistDaOs,
    type ItemDeChecklist,
    type ItemDeExecucao,
    execucaoApi,
    execucaoKeys,
} from "@/lib/api/execucao";
import type { ChecklistState, ExecutionStatus } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import {
    BLOCK_REASON_LABELS,
    EXECUTION_STATUS_COLORS,
    EXECUTION_STATUS_LABELS,
    PART_REQUEST_STATUS_COLORS,
    duracaoLabel,
    progressoLabel,
} from "@/lib/labels/execucao";
import { notify } from "@/lib/notify";
import { cx } from "@/utils/cx";

export function ExecucaoTab() {
    const { id = "" } = useParams();
    const { tenant, can, user } = useAuth();
    const queryClient = useQueryClient();

    const [pausando, setPausando] = useState(false);
    const [mudandoPrazo, setMudandoPrazo] = useState(false);
    const [pedindoPeca, setPedindoPeca] = useState<{ quoteItemId?: string | null; descricao?: string | null } | null>(null);
    const [itemSalvando, setItemSalvando] = useState<string | null>(null);
    const [checklistAberto, setChecklistAberto] = useState<string | null>(null);

    const consulta = useQuery({
        queryKey: execucaoKeys.os(tenant?.id, id),
        queryFn: () => execucaoApi.daOs(id),
        enabled: !!id,
    });

    const dados = consulta.data;
    const ehResponsavel = !dados?.os.mecanico || dados.os.mecanico.id === user?.id;
    const podeApontar = can("execucao.apontar", { isOwnRecord: ehResponsavel });
    const podeChecklist = can("execucao.checklist", { isOwnRecord: ehResponsavel });
    const podePedirPeca = can("execucao.pedir_peca", { isOwnRecord: ehResponsavel });
    const podeMarcarPronto = can("execucao.marcar_pronto", { isOwnRecord: ehResponsavel });
    const podeOrcar = can("orcamento.editar", { isOwnRecord: ehResponsavel });
    const podeAlterarPrazo = can("os.alterar_prazo", { isOwnRecord: ehResponsavel });

    async function recarregar() {
        await queryClient.invalidateQueries({ queryKey: execucaoKeys.todas(tenant?.id) });
        await queryClient.invalidateQueries({ queryKey: ["os", tenant?.id ?? null] });
    }

    const cronometro = useMutation({
        mutationFn: (quoteItemId?: string | null) => execucaoApi.iniciar(id, { quoteItemId }),
        onSuccess: async (resposta) => {
            if (resposta.fechouAnterior?.osNumero) {
                notify.warning(
                    `Cronômetro da OS #${resposta.fechouAnterior.osNumero} foi parado`,
                    "Só é possível ter um serviço em andamento por vez.",
                );
            }
            notify.success("Cronômetro iniciado");
            await recarregar();
        },
        onError: (error) => notify.warning("Não deu para iniciar", motivoOuMensagem(error)),
    });

    const item = useMutation({
        mutationFn: ({ itemId, status, motivoSkip }: { itemId: string; status: ExecutionStatus; motivoSkip?: string }) =>
            execucaoApi.itemExecucao(id, itemId, { status, motivoSkip }),
        onMutate: ({ itemId }) => setItemSalvando(itemId),
        onSettled: () => setItemSalvando(null),
        onSuccess: async () => {
            await recarregar();
        },
        onError: (error) => notify.warning("Não deu para atualizar o item", motivoOuMensagem(error)),
    });

    const checklist = useMutation({
        mutationFn: ({
            templateId,
            itemId,
            estado,
            nota,
            twiOk,
            pressaoPsi,
        }: {
            templateId: string;
            itemId: string;
            estado: ChecklistState;
            nota?: string | null;
            twiOk?: boolean | null;
            pressaoPsi?: number | null;
        }) => execucaoApi.responderChecklist(id, templateId, itemId, { estado, nota, twiOk, pressaoPsi }),
        onMutate: ({ itemId }) => setItemSalvando(itemId),
        onSettled: () => setItemSalvando(null),
        onSuccess: async () => {
            await queryClient.invalidateQueries({ queryKey: execucaoKeys.os(tenant?.id, id) });
        },
        onError: (error) => notify.warning("Não deu para salvar a resposta", motivoOuMensagem(error)),
    });

    const aoOrcamento = useMutation({
        mutationFn: (resultadoId: string) => execucaoApi.adicionarAoOrcamento(id, resultadoId),
        onSuccess: async () => {
            notify.success("Item adicionado ao orçamento", "Falta precificar e enviar ao cliente.");
            await recarregar();
        },
        onError: (error) => notify.warning("Não deu para adicionar ao orçamento", motivoOuMensagem(error)),
    });

    const pronto = useMutation({
        mutationFn: (marcarTodos: boolean) => execucaoApi.marcarPronto(id, { marcarTodosComoExecutados: marcarTodos }),
        onSuccess: async (resposta) => {
            notify.success(`OS #${resposta.os.numero} marcada como pronta`, "A recepção e o cliente foram avisados.");
            await recarregar();
        },
        onError: (error) => {
            const motivos = error instanceof ApiError ? (error.data?.motivos as string[] | undefined) : undefined;
            notify.warning("Ainda falta algo para marcar como pronta", motivos?.[0] ?? motivoOuMensagem(error));
        },
    });

    const checklistsVisiveis = useMemo<ChecklistDaOs[]>(() => dados?.checklists ?? [], [dados?.checklists]);

    if (consulta.isError) {
        return <ErrorState error={consulta.error} onRetry={() => consulta.refetch()} isRetrying={consulta.isFetching} />;
    }

    if (consulta.isLoading || !dados) {
        return (
            <div className="flex flex-col gap-4">
                <SkeletonCard lines={2} buttons={1} />
                <SkeletonCard lines={4} />
            </div>
        );
    }

    return (
        <div className="flex flex-col gap-6">
            {/* Cronômetro: no celular fica no topo, grudado, porque é o controle mais usado */}
            <div className="sticky top-14 z-10 -mx-4 bg-primary px-4 pb-2 lg:static lg:mx-0 lg:px-0 lg:pb-0">
                <Stopwatch
                    variant="bar"
                    startedAt={dados.cronometro.inicioEm}
                    accumulatedMinutes={dados.cronometro.minutosAcumulados}
                    readOnly={!podeApontar}
                    isBusy={cronometro.isPending}
                    onPause={() => setPausando(true)}
                    onResume={() => cronometro.mutate(null)}
                />
            </div>

            {/* Previsão: EXE-07 — mudar pede motivo e avisa o cliente */}
            {podeAlterarPrazo && dados.os.status !== "Ready" && (
                <div className="flex items-center justify-between gap-3 rounded-xl bg-primary p-3 ring-1 ring-secondary ring-inset">
                    <span className="flex min-w-0 items-center gap-2 text-sm text-secondary">
                        <Clock className={cx("size-4 shrink-0", dados.os.atrasada && "text-error-primary")} />
                        <span className="truncate">
                            {dados.os.prazo
                                ? `Prometido para ${new Date(dados.os.prazo).toLocaleString("pt-BR", { dateStyle: "short", timeStyle: "short" })}`
                                : "Sem previsão combinada"}
                        </span>
                    </span>
                    <Button size="md" color="tertiary" className="min-h-11 shrink-0" onClick={() => setMudandoPrazo(true)}>
                        Mudar previsão
                    </Button>
                </div>
            )}

            {/* ── Itens do serviço ───────────────────────────────────────────── */}
            <section className="flex flex-col gap-3">
                <div className="flex items-center justify-between gap-2">
                    <h2 className="text-lg font-semibold text-primary">Serviços a fazer</h2>
                    {dados.itens.length > 0 && (
                        <span className="text-sm text-tertiary">
                            {progressoLabel(dados.itens.filter((i) => i.execucao === "Done" || i.execucao === "Skipped").length, dados.itens.length)}
                        </span>
                    )}
                </div>

                {dados.itens.length === 0 ? (
                    <EmptyState
                        compact
                        icon={ClipboardCheck}
                        title="Nenhum item aprovado"
                        description="Os serviços aparecem aqui depois que o cliente aprova o orçamento."
                    />
                ) : (
                    <ul className="flex flex-col gap-3">
                        {dados.itens.map((linha) => (
                            <li key={linha.id}>
                                <ItemDoServico
                                    item={linha}
                                    isSaving={itemSalvando === linha.id}
                                    podeApontar={podeApontar}
                                    minutos={linha.minutosApontados}
                                    onStatus={(status, motivoSkip) => item.mutate({ itemId: linha.id, status, motivoSkip })}
                                    onIniciar={() => cronometro.mutate(linha.id)}
                                    onPedirPeca={() => setPedindoPeca({ quoteItemId: linha.id, descricao: linha.descricao })}
                                    podePedirPeca={podePedirPeca}
                                />
                            </li>
                        ))}
                    </ul>
                )}
            </section>

            {/* ── Checklists ─────────────────────────────────────────────────── */}
            {podeChecklist && checklistsVisiveis.length > 0 && (
                <section id="checklists" className="flex flex-col gap-3">
                    <h2 className="text-lg font-semibold text-primary">Checklists</h2>
                    {checklistsVisiveis.map((c) => {
                        const aberto = checklistAberto === c.templateId;
                        return (
                            <div key={c.templateId} className="rounded-xl bg-secondary p-3">
                                <button
                                    type="button"
                                    className="flex min-h-14 w-full items-center justify-between gap-3 text-left"
                                    aria-expanded={aberto}
                                    onClick={() => setChecklistAberto(aberto ? null : c.templateId)}
                                >
                                    <span className="min-w-0">
                                        <span className="block truncate text-md font-semibold text-primary">{c.nome}</span>
                                        <span className="text-xs text-tertiary">
                                            {c.tipoRotulo}
                                            {c.exigidoNoPronto ? " · obrigatório para Pronto" : ""}
                                        </span>
                                    </span>
                                    <Badge color={c.respondidos >= c.total ? "success" : "gray"} size="md">
                                        {c.progresso}
                                    </Badge>
                                </button>

                                {aberto && (
                                    <div className="mt-3">
                                        <ChecklistForm
                                            template={c}
                                            pendingItemId={itemSalvando}
                                            isDisabled={checklist.isPending}
                                            onChange={(itemId, estado, extra) =>
                                                checklist.mutate({
                                                    templateId: c.templateId,
                                                    itemId,
                                                    estado,
                                                    nota: extra?.nota,
                                                    twiOk: extra?.twiOk,
                                                    pressaoPsi: extra?.pressaoPsi,
                                                })
                                            }
                                            onAddToQuote={
                                                podeOrcar
                                                    ? (alvo: ItemDeChecklist) => alvo.resultadoId && aoOrcamento.mutate(alvo.resultadoId)
                                                    : undefined
                                            }
                                        />
                                    </div>
                                )}
                            </div>
                        );
                    })}
                </section>
            )}

            {/* ── Pedidos de peça ────────────────────────────────────────────── */}
            <section className="flex flex-col gap-3">
                <div className="flex items-center justify-between gap-2">
                    <h2 className="text-lg font-semibold text-primary">Peças</h2>
                    {podePedirPeca && (
                        <Button size="md" color="secondary" className="min-h-11" iconLeading={Plus} onClick={() => setPedindoPeca({})}>
                            Pedir peça
                        </Button>
                    )}
                </div>

                {dados.pedidosPeca.length === 0 ? (
                    <p className="text-sm text-tertiary">Nenhuma peça pedida nesta OS.</p>
                ) : (
                    <ul className="flex flex-col gap-2">
                        {dados.pedidosPeca.map((p) => (
                            <li
                                key={p.id}
                                className="flex items-center justify-between gap-3 rounded-xl bg-primary p-3 ring-1 ring-secondary ring-inset"
                            >
                                <div className="min-w-0">
                                    <p className="truncate text-md font-medium text-primary">
                                        {p.quantidade > 1 ? `${p.quantidade}× ` : ""}
                                        {p.descricao}
                                    </p>
                                    <p className="text-xs text-tertiary">
                                        {p.urgencia === "Blocking" ? "Para o serviço" : "Normal"}
                                        {p.previsao ? ` · previsão ${p.previsao.split("-").reverse().join("/")}` : ""}
                                        {p.nota ? ` · ${p.nota}` : ""}
                                    </p>
                                </div>
                                <Badge color={PART_REQUEST_STATUS_COLORS[p.status]} size="md">
                                    {p.statusRotulo}
                                </Badge>
                            </li>
                        ))}
                    </ul>
                )}
            </section>

            {/* ── Apontamentos ──────────────────────────────────────────────── */}
            {dados.apontamentos.length > 0 && (
                <section className="flex flex-col gap-3">
                    <div className="flex items-center justify-between gap-2">
                        <h2 className="text-lg font-semibold text-primary">Apontamentos</h2>
                        <span className="text-sm text-tertiary">{duracaoLabel(dados.minutosTotais)} no total</span>
                    </div>
                    <ul className="flex flex-col divide-y divide-secondary rounded-xl bg-primary ring-1 ring-secondary ring-inset">
                        {dados.apontamentos.map((a) => (
                            <li key={a.id} className="flex items-center justify-between gap-3 p-3">
                                <div className="min-w-0">
                                    <p className="truncate text-sm font-medium text-primary">
                                        {a.tipoRotulo}
                                        {a.usuarioNome ? ` · ${a.usuarioNome}` : ""}
                                    </p>
                                    <p className="text-xs text-tertiary">
                                        {a.origemRotulo}
                                        {a.motivoPausaRotulo ? ` · ${a.motivoPausaRotulo}` : ""}
                                        {a.nota ? ` · ${a.nota}` : ""}
                                    </p>
                                </div>
                                <span className={cx("shrink-0 text-sm tabular-nums", a.ativo ? "text-brand-secondary" : "text-secondary")}>
                                    {a.ativo ? "rodando" : duracaoLabel(a.minutos)}
                                </span>
                            </li>
                        ))}
                    </ul>
                </section>
            )}

            {/* ── Marcar pronto ─────────────────────────────────────────────── */}
            {podeMarcarPronto && (
                <section className="flex flex-col gap-3 rounded-xl bg-secondary p-4">
                    <h2 className="text-lg font-semibold text-primary">Terminar o serviço</h2>

                    {dados.pronto.motivos.length > 0 ? (
                        <ul className="flex flex-col gap-1.5">
                            {dados.pronto.motivos.map((motivo) => (
                                <li key={motivo} className="flex items-start gap-2 text-sm text-secondary">
                                    <AlertTriangle className="mt-0.5 size-4 shrink-0 text-warning-primary" />
                                    {motivo}
                                </li>
                            ))}
                        </ul>
                    ) : (
                        <p className="flex items-center gap-2 text-sm text-success-primary">
                            <CheckCircle className="size-4 shrink-0" />
                            Tudo pronto para marcar como concluída.
                        </p>
                    )}

                    <div className="flex flex-col gap-2 sm:flex-row">
                        <Button
                            size="lg"
                            className="min-h-14 flex-1"
                            isLoading={pronto.isPending}
                            isDisabled={!dados.pronto.podeMarcar && dados.pronto.itensEmAberto.length === 0}
                            onClick={() => pronto.mutate(false)}
                        >
                            Marcar pronto
                        </Button>
                        {dados.pronto.itensEmAberto.length > 0 && (
                            <Button
                                size="lg"
                                color="secondary"
                                className="min-h-14"
                                isLoading={pronto.isPending}
                                onClick={() => pronto.mutate(true)}
                            >
                                Marcar todos como feitos e concluir
                            </Button>
                        )}
                    </div>
                </section>
            )}

            <PauseReasonSheet
                open={pausando}
                onClose={() => setPausando(false)}
                osId={id}
                osNumero={dados.os.numero}
                onPaused={() => recarregar()}
                onPedirPeca={() => setPedindoPeca({})}
            />

            <PartRequestSheet
                open={!!pedindoPeca}
                onClose={() => setPedindoPeca(null)}
                osId={id}
                osNumero={dados.os.numero}
                quoteItemId={pedindoPeca?.quoteItemId ?? null}
                descricaoInicial={pedindoPeca?.descricao ?? null}
            />

            <EtaSheet
                open={mudandoPrazo}
                onClose={() => setMudandoPrazo(false)}
                osId={id}
                osNumero={dados.os.numero}
                prazoAtual={dados.os.prazo}
            />
        </div>
    );
}

interface ItemDoServicoProps {
    item: ItemDeExecucao;
    minutos: number;
    isSaving?: boolean;
    podeApontar: boolean;
    podePedirPeca: boolean;
    onStatus: (status: ExecutionStatus, motivoSkip?: string) => void;
    onIniciar: () => void;
    onPedirPeca: () => void;
}

function ItemDoServico({
    item,
    minutos,
    isSaving,
    podeApontar,
    podePedirPeca,
    onStatus,
    onIniciar,
    onPedirPeca,
}: ItemDoServicoProps) {
    const [pedindoMotivo, setPedindoMotivo] = useState(false);
    const [motivo, setMotivo] = useState("");

    const feito = item.execucao === "Done";
    const pulado = item.execucao === "Skipped";

    return (
        <div
            className={cx(
                "flex flex-col gap-3 rounded-xl bg-primary p-3 ring-1 ring-secondary ring-inset",
                item.execucao === "Blocked" && "ring-warning",
                feito && "bg-secondary",
            )}
        >
            <div className="flex items-start justify-between gap-3">
                <div className="min-w-0">
                    <p className={cx("text-md font-medium text-primary", (feito || pulado) && "line-through opacity-70")}>
                        {item.quantidade > 1 ? `${item.quantidade}× ` : ""}
                        {item.descricao}
                    </p>
                    <p className="text-xs text-tertiary">
                        {item.round > 1 ? `Adicional (round ${item.round}) · ` : ""}
                        {item.minutosEstimados ? `previsto ${duracaoLabel(item.minutosEstimados)}` : "sem previsão"}
                        {minutos > 0 ? ` · apontado ${duracaoLabel(minutos)}` : ""}
                        {item.motivoBloqueio ? ` · ${BLOCK_REASON_LABELS[item.motivoBloqueio] ?? item.motivoBloqueio}` : ""}
                        {item.motivoSkip ? ` · ${item.motivoSkip}` : ""}
                    </p>
                </div>
                <Badge color={EXECUTION_STATUS_COLORS[item.execucao]} size="md">
                    {EXECUTION_STATUS_LABELS[item.execucao]}
                </Badge>
            </div>

            {podeApontar && !feito && (
                <div className="flex flex-wrap gap-2">
                    {item.execucao === "NotStarted" && (
                        <Button size="md" className="min-h-11" isDisabled={isSaving} onClick={onIniciar}>
                            Começar este
                        </Button>
                    )}
                    <Button
                        size="md"
                        color="secondary"
                        className="min-h-11"
                        isLoading={isSaving}
                        onClick={() => onStatus("Done")}
                    >
                        Marcar feito
                    </Button>
                    {podePedirPeca && (
                        <Button size="md" color="tertiary" className="min-h-11" iconLeading={Package} onClick={onPedirPeca}>
                            Pedir peça
                        </Button>
                    )}
                    {!pulado && (
                        <Button
                            size="md"
                            color="tertiary"
                            className="min-h-11"
                            isDisabled={isSaving}
                            onClick={() => setPedindoMotivo((v) => !v)}
                        >
                            Não fiz
                        </Button>
                    )}
                </div>
            )}

            {pedindoMotivo && (
                <form
                    className="flex flex-col gap-2 sm:flex-row"
                    onSubmit={(e) => {
                        e.preventDefault();
                        if (!motivo.trim()) return;
                        onStatus("Skipped", motivo.trim());
                        setPedindoMotivo(false);
                        setMotivo("");
                    }}
                >
                    <input
                        className="min-h-11 flex-1 rounded-lg bg-primary px-3 text-md text-primary ring-1 ring-primary outline-focus-ring ring-inset focus-visible:outline-2"
                        placeholder="Por que não foi feito?"
                        value={motivo}
                        maxLength={200}
                        onChange={(e) => setMotivo(e.target.value)}
                    />
                    <Button size="md" color="secondary" className="min-h-11" type="submit" isDisabled={!motivo.trim()}>
                        Salvar motivo
                    </Button>
                </form>
            )}
        </div>
    );
}

/** 409 `transicao_invalida` traz `motivos[]`: o primeiro motivo é mais útil que a mensagem genérica. */
function motivoOuMensagem(error: unknown): string {
    if (error instanceof ApiError) {
        const motivos = error.data?.motivos as string[] | undefined;
        if (motivos?.length) return motivos[0];
    }
    return errorMessage(error, "Tente de novo.");
}
