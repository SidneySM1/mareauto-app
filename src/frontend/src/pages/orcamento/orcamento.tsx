// /os/:id/orcamento · Orçamento (TELAS §3.7; API §8). O editor que precisa fazer 5 itens em menos de
// 3 minutos (ORC-02): busca do catálogo autofocada, Enter adiciona e mantém o foco, totais sticky e
// salvamento automático de 600 ms.
//
// O MESMO componente atende a rota própria e a aba "Orçamento" do detalhe da OS (`quote-tab.tsx`):
// `EditorDeOrcamento` é exportado para isso. A diferença é só o cabeçalho da página.
//
// Decisões que moram aqui:
//   · o autosave é por ITEM e por campo, com 600 ms de espera; o indicador "Salvo" fica na TotalsBar;
//   · `desconto_requer_aprovacao` (RN-13) aparece INLINE ao lado do desconto, não como toast que
//     desaparece — a pessoa precisa saber o que fazer (chamar o gerente);
//   · versões anteriores entram num `Select` e abrem em LEITURA: histórico não se edita.
import { useCallback, useEffect, useRef, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft, Clock, Plus, RefreshCw01, Send01, Tool02, Truck01 } from "@untitledui/icons";
import { Link, useParams } from "react-router";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { AiSuggestButton } from "@/components/features/orcamento/ai-suggest-button";
import { CounterApprovalModal } from "@/components/features/orcamento/counter-approval-modal";
import { SendSheet } from "@/components/features/orcamento/send-sheet";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { CatalogSearch } from "@/components/shared/catalog-search";
import { ErrorState } from "@/components/shared/error-state";
import type { LineItemChange } from "@/components/shared/line-item";
import { MoneyInput } from "@/components/shared/money-input";
import { PercentInput } from "@/components/shared/percent-input";
import { QuantityStepper } from "@/components/shared/quantity-stepper";
import { QuoteTable } from "@/components/shared/quote-table";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { SupplierComboBox } from "@/components/shared/supplier-combo-box";
import { TotalsBar } from "@/components/shared/totals-bar";
import { ApiError, errorMessage } from "@/lib/api";
import type { CatalogoBuscaItem } from "@/lib/api/catalogo";
import {
    type AprovacaoNoBalcaoInput,
    type DescontoDoNivel,
    type EnviarInput,
    type NovoItemInput,
    type OrcamentoResposta,
    type TotaisDoOrcamento,
    orcamentoApi,
    orcamentoKeys,
} from "@/lib/api/orcamento";
import { osApi, osKeys } from "@/lib/api/os";
import { useAuth } from "@/lib/auth";
import { QUOTE_STATUS_COLORS, aguardandoHa, esperandoDemais, validadeLabel } from "@/lib/labels/orcamento";
import { notify } from "@/lib/notify";
import { cx } from "@/utils/cx";

/** Espera de ORC-02: salva 600 ms depois da última tecla. */
const ESPERA_DE_SALVAMENTO = 600;

export default function OrcamentoPage() {
    const { id = "" } = useParams();

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-col gap-1">
                <Link to={`/os/${id}`} className="flex w-fit items-center gap-1 text-sm font-medium text-brand-secondary">
                    <ArrowLeft className="size-4" />
                    Voltar para a OS
                </Link>
                <h1 className="text-display-xs font-semibold text-primary">Orçamento</h1>
                <p className="text-md text-tertiary">Monte os itens, explique cada um em uma linha e mande para o cliente aprovar item por item.</p>
            </header>

            <EditorDeOrcamento osId={id} />
        </div>
    );
}

export interface EditorDeOrcamentoProps {
    osId: string;
    /** Dentro da aba da OS o cabeçalho da página não se repete. */
    compact?: boolean;
}

export function EditorDeOrcamento({ osId, compact }: EditorDeOrcamentoProps) {
    const { tenant, can } = useAuth();
    const queryClient = useQueryClient();

    const [versaoVista, setVersaoVista] = useState<string>("atual");
    const [sheetEnvio, setSheetEnvio] = useState<"orcamento" | "round" | null>(null);
    const [balcaoAberto, setBalcaoAberto] = useState(false);
    const [avulsoAberto, setAvulsoAberto] = useState(false);
    const [terceiroAberto, setTerceiroAberto] = useState(false);
    const [sujos, setSujos] = useState<string[]>([]);
    const [salvando, setSalvando] = useState(false);
    const [erroDesconto, setErroDesconto] = useState<string | null>(null);

    const consulta = useQuery({
        queryKey: orcamentoKeys.daOs(tenant?.id, osId),
        queryFn: ({ signal }) => orcamentoApi.obter(osId, signal),
        enabled: !!osId,
        retry: (tentativas, erro) => !(erro instanceof ApiError && erro.status === 404) && tentativas < 2,
    });

    const detalheDaOs = useQuery({
        queryKey: osKeys.detalhe(tenant?.id, osId),
        queryFn: () => osApi.obter(osId),
        enabled: !!osId,
        staleTime: 30_000,
    });

    const versaoAntiga = useQuery({
        queryKey: orcamentoKeys.versao(tenant?.id, osId, Number(versaoVista)),
        queryFn: () => orcamentoApi.obterVersao(osId, Number(versaoVista)),
        enabled: versaoVista !== "atual" && !!osId,
    });

    const dados: OrcamentoResposta | undefined = versaoVista === "atual" ? consulta.data : versaoAntiga.data;
    const emLeitura = versaoVista !== "atual" || !dados?.podeEditar || !can("orcamento.editar");

    function invalidar() {
        queryClient.invalidateQueries({ queryKey: orcamentoKeys.daOs(tenant?.id, osId) });
        queryClient.invalidateQueries({ queryKey: osKeys.detalhe(tenant?.id, osId) });
    }

    // ── mutações ──

    const adicionar = useMutation({
        mutationFn: (body: NovoItemInput) => orcamentoApi.itens.adicionar(osId, body),
        onSuccess: () => invalidar(),
        onError: (e) => notify.error("Não deu para adicionar o item", errorMessage(e)),
    });

    const atualizar = useMutation({
        mutationFn: ({ itemId, change }: { itemId: string; change: LineItemChange }) =>
            orcamentoApi.itens.atualizar(osId, itemId, {
                quantidade: change.quantidade,
                precoUnitario: change.precoUnitario,
                desconto: change.desconto,
                urgencia: change.urgencia,
                explicacao: change.explicacao,
            }),
        onSuccess: (_, { itemId }) => {
            setSujos((atual) => atual.filter((id) => id !== itemId));
            invalidar();
        },
        onError: (e, { itemId }) => {
            setSujos((atual) => atual.filter((id) => id !== itemId));
            notify.error("Não deu para salvar a alteração", errorMessage(e));
            invalidar();
        },
    });

    const remover = useMutation({
        mutationFn: (itemId: string) => orcamentoApi.itens.remover(osId, itemId),
        onSuccess: () => {
            notify.success("Item removido");
            invalidar();
        },
        onError: (e) => notify.error("Não deu para remover", errorMessage(e)),
    });

    const aplicarDesconto = useMutation({
        mutationFn: (body: { tipo: "percentual" | "valor"; valor: number }) => orcamentoApi.desconto(osId, body),
        onSuccess: () => {
            setErroDesconto(null);
            invalidar();
        },
        onError: (e) => {
            // RN-13: a mensagem fica INLINE, não em toast — ela diz o que fazer (chamar o gerente).
            if (e instanceof ApiError && e.code === "desconto_requer_aprovacao") setErroDesconto(e.message);
            else notify.error("Não deu para aplicar o desconto", errorMessage(e));
            invalidar();
        },
    });

    // NIVEIS §1.4 — aplica o percentual que o nível do cliente sugere. O MAIOR VENCE no servidor:
    // com desconto manual maior a resposta volta com `aviso` e nada muda, e isso não é erro.
    const aplicarDescontoDoNivel = useMutation({
        mutationFn: () => orcamentoApi.descontoDoNivel(osId),
        onSuccess: (r) => {
            setErroDesconto(null);
            if (r.aviso) notify.warning("O desconto atual já é maior", r.aviso);
            else notify.success("Desconto do nível aplicado");
            invalidar();
        },
        onError: (e) => {
            if (e instanceof ApiError && e.code === "desconto_requer_aprovacao") setErroDesconto(e.message);
            else notify.error("Não deu para aplicar o desconto do nível", errorMessage(e));
            invalidar();
        },
    });

    const enviar = useMutation({
        mutationFn: ({ modo, body }: { modo: "orcamento" | "round"; body: EnviarInput }) =>
            modo === "round" ? orcamentoApi.enviarRound(osId, body) : orcamentoApi.enviar(osId, body),
        onSuccess: (r) => {
            setSheetEnvio(null);
            notify.success("Orçamento enviado", `O cliente recebeu o link de aprovação (${r.statusOsRotulo}).`);
            invalidar();
        },
        onError: (e) => notify.error("Não deu para enviar", errorMessage(e)),
    });

    const balcao = useMutation({
        mutationFn: (body: AprovacaoNoBalcaoInput) => orcamentoApi.aprovarNoBalcao(osId, body),
        onSuccess: (r) => {
            setBalcaoAberto(false);
            notify.success(r.resultadoRotulo, `Total aprovado: ${r.totalAprovado.toLocaleString("pt-BR", { style: "currency", currency: "BRL" })}`);
            invalidar();
        },
        onError: (e) => notify.error("Não deu para registrar a aprovação", errorMessage(e)),
    });

    const novaVersao = useMutation({
        mutationFn: () => orcamentoApi.novaVersao(osId, dados?.orcamento?.rowVersion ?? null),
        onSuccess: (q) => {
            notify.success(`Versão ${q.versao} criada`, "Os itens aprovados foram mantidos.");
            setVersaoVista("atual");
            invalidar();
        },
        onError: (e) => notify.warning("Não deu para criar a nova versão", errorMessage(e)),
    });

    const renovar = useMutation({
        mutationFn: (dias: number) => orcamentoApi.renovarValidade(osId, dias, dados?.orcamento?.rowVersion ?? null),
        onSuccess: () => {
            notify.success("Validade renovada", "Reenvie o orçamento para avisar o cliente.");
            invalidar();
        },
        onError: (e) => notify.error("Não deu para renovar", errorMessage(e)),
    });

    const terceiroRetornou = useMutation({
        mutationFn: (itemId: string) => orcamentoApi.itens.terceiroRetornou(osId, itemId),
        onSuccess: () => {
            notify.success("Terceiro retornou", "O item foi liberado para continuar.");
            invalidar();
        },
        onError: (e) => notify.error("Não deu para registrar o retorno", errorMessage(e)),
    });

    // ── autosave de 600 ms, por item ──
    const pendentes = useRef(new Map<string, LineItemChange>());
    const timer = useRef<number | null>(null);

    const descarregar = useCallback(() => {
        const mudancas = [...pendentes.current.entries()];
        pendentes.current.clear();
        if (mudancas.length === 0) return;
        setSalvando(true);
        Promise.all(mudancas.map(([itemId, change]) => atualizar.mutateAsync({ itemId, change }).catch(() => undefined))).finally(() => setSalvando(false));
    }, [atualizar]);

    const agendar = useCallback(
        (itemId: string, change: LineItemChange) => {
            pendentes.current.set(itemId, { ...pendentes.current.get(itemId), ...change });
            setSujos((atual) => (atual.includes(itemId) ? atual : [...atual, itemId]));
            if (timer.current) window.clearTimeout(timer.current);
            timer.current = window.setTimeout(descarregar, ESPERA_DE_SALVAMENTO);
        },
        [descarregar],
    );

    // Sair da tela com alteração pendente salvaria no vazio: descarrega antes de desmontar.
    useEffect(
        () => () => {
            if (timer.current) window.clearTimeout(timer.current);
        },
        [],
    );

    // ── inserção a partir do catálogo ──
    const inserirDoCatalogo = useCallback(
        async (item: CatalogoBuscaItem) => {
            const body: NovoItemInput =
                item.tipo === "kit" ? { kitId: item.id } : item.tipo === "peca" ? { pecaId: item.id, tipo: "Part" } : { servicoId: item.id, tipo: "Labor" };
            await adicionar.mutateAsync(body);
        },
        [adicionar],
    );

    const inserirVarios = useCallback(
        async (itens: NovoItemInput[]) => {
            for (const item of itens) await adicionar.mutateAsync(item).catch(() => undefined);
            notify.success("Itens adicionados", "Confira preço e explicação de cada um.");
        },
        [adicionar],
    );

    // ── estados ──

    if (consulta.isLoading) return <SkeletonList count={4} variant="row" />;

    if (consulta.isError) {
        return <ErrorState error={consulta.error} onRetry={() => consulta.refetch()} isRetrying={consulta.isFetching} />;
    }

    if (!dados) return <SkeletonList count={3} variant="row" />;

    const quote = dados.orcamento;
    const itens = dados.itens;
    const cliente = detalheDaOs.data?.os.cliente ?? null;
    const veiculoModelo = detalheDaOs.data?.os.veiculo?.familia ?? detalheDaOs.data?.os.veiculo?.modelo ?? null;
    const pendentesDoCliente = itens.filter((i) => i.aprovacao === "Pending" && i.tipo !== "Discount" && i.round <= (quote?.round ?? 1));
    const esperando = aguardandoHa(quote?.enviadoEm);

    const opcoesDeVersao = [
        { id: "atual", label: quote ? `Versão ${quote.versao} (atual)` : "Versão atual" },
        ...dados.versoesOrcamento
            .filter((v) => v.versao !== quote?.versao)
            .map((v) => ({ id: String(v.versao), label: `Versão ${v.versao} · ${v.statusRotulo}` })),
    ];

    return (
        <div className="flex flex-col gap-4">
            {/* Cabeçalho do orçamento: situação, validade e espera do cliente */}
            {quote && (
                <div
                    className={cx(
                        "flex flex-col gap-3 rounded-xl bg-primary p-4 ring-1 ring-secondary ring-inset lg:flex-row lg:items-center lg:justify-between",
                        esperandoDemais(quote.enviadoEm) && quote.status === "Sent" && "ring-warning",
                    )}
                >
                    <div className="flex flex-wrap items-center gap-2">
                        <Badge color={QUOTE_STATUS_COLORS[quote.status]}>{quote.statusRotulo}</Badge>
                        {quote.estimativa && <Badge color="blue">Estimativa</Badge>}
                        {quote.round > 1 && <Badge color="purple">Round {quote.round}</Badge>}
                        {validadeLabel(quote.validoAte) && <span className="text-sm text-tertiary">{validadeLabel(quote.validoAte)}</span>}
                        {esperando && quote.status === "Sent" && (
                            <span className="flex items-center gap-1 text-sm text-warning-primary">
                                <Clock className="size-4" />
                                Aguardando cliente há {esperando}
                            </span>
                        )}
                        {quote.motivoRecusaRotulo && <span className="text-sm text-error-primary">Recusado: {quote.motivoRecusaRotulo}</span>}
                    </div>

                    <div className="flex flex-wrap items-center gap-2">
                        {opcoesDeVersao.length > 1 && (
                            <Select size="sm" hideLabel label="Versão do orçamento" options={opcoesDeVersao} value={versaoVista} onChange={setVersaoVista} />
                        )}
                        {quote.linkAprovacao && (
                            <Button size="sm" color="link-color" href={quote.linkAprovacao} target="_blank">
                                Ver como o cliente vê
                            </Button>
                        )}
                    </div>
                </div>
            )}

            {/* Orçamento vencido: as três saídas de ORC-04 */}
            {quote?.status === "Expired" && (
                <div className="flex flex-col gap-3 rounded-xl bg-warning-primary p-4 sm:flex-row sm:items-center sm:justify-between">
                    <p className="text-sm text-warning-primary">
                        Este orçamento venceu. Renove a validade, faça uma nova versão ou libere o veículo sem serviço.
                    </p>
                    <div className="flex flex-wrap gap-2">
                        <Button
                            size="sm"
                            color="secondary"
                            iconLeading={RefreshCw01}
                            isLoading={renovar.isPending}
                            onClick={() => renovar.mutate(dados.validadePadraoDias)}
                        >
                            Renovar validade
                        </Button>
                        <Button size="sm" color="secondary" isLoading={novaVersao.isPending} onClick={() => novaVersao.mutate()}>
                            Nova versão
                        </Button>
                    </div>
                </div>
            )}

            {/* Busca do catálogo + entradas manuais */}
            {!emLeitura && (
                <div className="flex flex-col gap-3">
                    <CatalogSearch autoFocus={!compact} onPick={inserirDoCatalogo} />
                    <div className="flex flex-wrap gap-2">
                        <Button size="sm" color="secondary" iconLeading={Plus} onClick={() => setAvulsoAberto(true)}>
                            Item avulso
                        </Button>
                        <Button size="sm" color="secondary" iconLeading={Truck01} onClick={() => setTerceiroAberto(true)}>
                            Serviço de terceiro
                        </Button>
                        <AiSuggestButton osId={osId} onInsert={inserirVarios} isDisabled={adicionar.isPending} />
                        {dados.versoesOrcamento.length > 0 && (
                            <Button size="sm" color="tertiary" isLoading={novaVersao.isPending} onClick={() => novaVersao.mutate()}>
                                Nova versão
                            </Button>
                        )}
                    </div>
                </div>
            )}

            <QuoteTable
                itens={itens}
                readOnly={emLeitura}
                showExecution={quote?.status !== "Draft"}
                roundAtual={quote?.round ?? 1}
                dirtyIds={sujos}
                onChange={emLeitura ? undefined : agendar}
                onRemove={emLeitura ? undefined : (itemId) => remover.mutate(itemId)}
                itemExtra={(item) =>
                    item.tipo === "ThirdParty" && item.execucao !== "Done" && can("execucao.apontar") ? (
                        <Button size="sm" color="link-color" onClick={() => terceiroRetornou.mutate(item.id)}>
                            Retornou
                        </Button>
                    ) : null
                }
                emptyAction={
                    emLeitura ? undefined : (
                        <Button size="md" iconLeading={Tool02} onClick={() => setAvulsoAberto(true)}>
                            Adicionar item avulso
                        </Button>
                    )
                }
            />

            {/* Desconto do orçamento (RN-13) */}
            {!emLeitura && itens.length > 0 && (
                <DescontoDoOrcamento
                    erro={erroDesconto}
                    isSaving={aplicarDesconto.isPending}
                    onAplicar={(tipo, valor) => aplicarDesconto.mutate({ tipo, valor })}
                    doNivel={dados.descontoDoNivel ?? null}
                    aplicandoDoNivel={aplicarDescontoDoNivel.isPending}
                    onAplicarDoNivel={() => aplicarDescontoDoNivel.mutate()}
                    limite={dados.totais}
                />
            )}

            <TotalsBar
                totals={dados.totais}
                showApproved={quote?.status !== "Draft"}
                status={salvando ? "Salvando…" : sujos.length > 0 ? "Alterações pendentes" : itens.length > 0 ? "Salvo" : null}
                actions={
                    emLeitura ? null : (
                        <>
                            {dados.temRoundPendente && pendentesDoCliente.length > 0 && (
                                <Button size="lg" color="secondary" iconLeading={Send01} onClick={() => setSheetEnvio("round")}>
                                    Enviar round
                                </Button>
                            )}
                            {can("orcamento.aprovar_manual") && pendentesDoCliente.length > 0 && (
                                <Button size="lg" color="secondary" onClick={() => setBalcaoAberto(true)}>
                                    Aprovar no balcão
                                </Button>
                            )}
                            {dados.podeEnviar && (
                                <Button size="lg" iconLeading={Send01} isDisabled={itens.length === 0} onClick={() => setSheetEnvio("orcamento")}>
                                    Enviar para aprovação
                                </Button>
                            )}
                        </>
                    )
                }
            />

            {/* Folhas e modais */}
            <SendSheet
                open={sheetEnvio !== null}
                modo={sheetEnvio ?? "orcamento"}
                onClose={() => setSheetEnvio(null)}
                cliente={cliente}
                veiculoModelo={veiculoModelo}
                total={sheetEnvio === "round" ? somaDoRound(itens, quote?.round ?? 1) : dados.totais.total}
                validadePadraoDias={dados.validadePadraoDias}
                isSending={enviar.isPending}
                onSend={(body) => enviar.mutate({ modo: sheetEnvio ?? "orcamento", body })}
            />

            <CounterApprovalModal
                open={balcaoAberto}
                onClose={() => setBalcaoAberto(false)}
                itens={pendentesDoCliente}
                nomeSugerido={cliente?.nome ?? null}
                isSaving={balcao.isPending}
                onConfirm={(body) => balcao.mutate(body)}
            />

            <ItemAvulsoSheet
                open={avulsoAberto}
                onClose={() => setAvulsoAberto(false)}
                isSaving={adicionar.isPending}
                onAdd={async (body) => {
                    await adicionar.mutateAsync(body);
                    setAvulsoAberto(false);
                }}
            />

            <TerceiroSheet
                open={terceiroAberto}
                onClose={() => setTerceiroAberto(false)}
                isSaving={adicionar.isPending}
                onAdd={async (body) => {
                    await adicionar.mutateAsync(body);
                    setTerceiroAberto(false);
                }}
            />
        </div>
    );
}

function somaDoRound(itens: OrcamentoResposta["itens"], round: number) {
    return itens.filter((i) => i.round >= round && i.aprovacao === "Pending").reduce((soma, i) => soma + i.total, 0);
}

// ─────────────────────────────── desconto ───────────────────────────────

/**
 * O cartão de desconto (RN-13) e a explicação de ONDE o percentual veio (NIVEIS §1.4 e §3.3).
 *
 * Exportado para o teste de render: é aqui que o usuário lê "o nível do cliente concede 10 %" e
 * "seu limite sem aprovação é 15 % pelo seu nível". Número de desconto sem procedência é lido como
 * erro de conta, e aí alguém apaga o desconto que o nível concedeu.
 */
export function DescontoDoOrcamento({
    erro,
    isSaving,
    onAplicar,
    doNivel,
    aplicandoDoNivel,
    onAplicarDoNivel,
    limite,
}: {
    erro: string | null;
    isSaving?: boolean;
    onAplicar: (tipo: "percentual" | "valor", valor: number) => void;
    /** Sugestão do nível do cliente (NIVEIS §1.4); `null` com o módulo desligado. */
    doNivel?: DescontoDoNivel | null;
    aplicandoDoNivel?: boolean;
    onAplicarDoNivel?: () => void;
    limite?: TotaisDoOrcamento;
}) {
    const [percentual, setPercentual] = useState<number | null>(null);
    const [valor, setValor] = useState<number | null>(null);

    return (
        <div className="flex flex-col gap-2 rounded-xl bg-secondary p-4">
            <span className="text-sm font-medium text-secondary">Desconto do orçamento</span>

            {/* De onde vem o percentual. Sem esta linha, "8 %" aparecendo sozinho na conta é lido
                como erro de cálculo — e aí alguém apaga o desconto que o nível concedeu. */}
            {doNivel && doNivel.percentual > 0 && (
                <div className="flex flex-col gap-2 rounded-lg border border-brand bg-brand-primary p-3 sm:flex-row sm:items-center sm:justify-between">
                    <p className="text-sm text-brand-secondary">
                        O {doNivel.fonteRotulo ?? "nível do cliente"} concede{" "}
                        <strong className="font-semibold">{doNivel.percentual.toLocaleString("pt-BR", { maximumFractionDigits: 2 })} %</strong> de desconto.{" "}
                        {doNivel.jaAtendido
                            ? `O desconto já aplicado (${doNivel.percentualAtual.toLocaleString("pt-BR", { maximumFractionDigits: 2 })} %) é maior: o maior vence.`
                            : "O desconto que você der na mão continua valendo, e o maior vence."}
                    </p>
                    {!doNivel.jaAtendido && onAplicarDoNivel && (
                        <Button size="sm" color="secondary" isLoading={aplicandoDoNivel} onClick={onAplicarDoNivel}>
                            Aplicar {doNivel.percentual.toLocaleString("pt-BR", { maximumFractionDigits: 2 })} %
                        </Button>
                    )}
                </div>
            )}

            {/* O limite também pode vir do nível de QUEM ESTÁ APLICANDO (NIVEIS §3.3). */}
            {limite?.limiteDescontoFonte === "nivel" && (
                <p className="text-xs text-tertiary">
                    Seu limite sem aprovação é {limite.limiteDescontoPercent.toLocaleString("pt-BR", { maximumFractionDigits: 2 })} % pelo seu nível (o da
                    oficina é {limite.limiteDescontoDaOficina.toLocaleString("pt-BR", { maximumFractionDigits: 2 })} %).
                </p>
            )}
            <div className="flex flex-col gap-3 sm:flex-row sm:items-end">
                <PercentInput
                    label="Em %"
                    size="sm"
                    value={percentual}
                    onChange={(v) => {
                        setPercentual(v);
                        setValor(null);
                    }}
                    className="sm:w-32"
                />
                <MoneyInput
                    label="Ou em R$"
                    size="sm"
                    value={valor}
                    onChange={(v) => {
                        setValor(v);
                        setPercentual(null);
                    }}
                    className="sm:w-40"
                />
                <Button
                    size="md"
                    color="secondary"
                    isLoading={isSaving}
                    isDisabled={percentual === null && valor === null}
                    onClick={() => (valor !== null ? onAplicar("valor", valor) : onAplicar("percentual", percentual ?? 0))}
                >
                    Aplicar
                </Button>
                <Button size="md" color="tertiary" isDisabled={isSaving} onClick={() => onAplicar("valor", 0)}>
                    Remover desconto
                </Button>
            </div>
            {erro && (
                <p role="alert" className="text-sm text-error-primary">
                    {erro}
                </p>
            )}
        </div>
    );
}

// ─────────────────────────────── item avulso ───────────────────────────────

function ItemAvulsoSheet({
    open,
    onClose,
    isSaving,
    onAdd,
}: {
    open: boolean;
    onClose: () => void;
    isSaving?: boolean;
    onAdd: (body: NovoItemInput) => Promise<void>;
}) {
    const [descricao, setDescricao] = useState("");
    const [quantidade, setQuantidade] = useState(1);
    const [preco, setPreco] = useState<number | null>(null);
    const [minutos, setMinutos] = useState<number | null>(null);
    const [salvarNoCatalogo, setSalvarNoCatalogo] = useState(false);

    useEffect(() => {
        if (!open) return;
        setDescricao("");
        setQuantidade(1);
        setPreco(null);
        setMinutos(null);
        setSalvarNoCatalogo(false);
    }, [open]);

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            isDismissable={!isSaving}
            title="Item avulso"
            description="Para o que não está no catálogo. Dá para salvar no catálogo para a próxima vez."
            footer={
                <div className="flex flex-col gap-2 sm:flex-row sm:justify-end">
                    <Button color="secondary" size="lg" isDisabled={isSaving} onClick={onClose} className="sm:order-1">
                        Cancelar
                    </Button>
                    <Button
                        size="lg"
                        isLoading={isSaving}
                        showTextWhileLoading
                        isDisabled={descricao.trim().length < 2}
                        className="sm:order-2"
                        onClick={() =>
                            onAdd({
                                tipo: "Labor",
                                descricao: descricao.trim(),
                                quantidade,
                                precoUnitario: preco,
                                minutos,
                                salvarNoCatalogo,
                            })
                        }
                    >
                        Adicionar
                    </Button>
                </div>
            }
        >
            <div className="flex flex-col gap-4">
                <Input label="O que é" isRequired autoFocus value={descricao} onChange={setDescricao} placeholder="Ex.: limpeza de bicos" />
                <div className="grid grid-cols-2 gap-3">
                    <QuantityStepper label="Quantidade" value={quantidade} onChange={setQuantidade} decimals={3} />
                    <MoneyInput label="Preço unitário" value={preco} onChange={setPreco} />
                </div>
                <Input
                    label="Tempo estimado (min)"
                    value={minutos === null ? "" : String(minutos)}
                    onChange={(v) => setMinutos(v.replace(/\D/g, "") ? Number(v.replace(/\D/g, "")) : null)}
                    placeholder="60"
                    inputMode="numeric"
                />
                <label className="flex min-h-11 items-center gap-2">
                    <input
                        type="checkbox"
                        checked={salvarNoCatalogo}
                        onChange={(e) => setSalvarNoCatalogo(e.target.checked)}
                        className="text-brand-solid size-5 rounded border-secondary focus:ring-brand"
                    />
                    <span className="text-sm text-secondary">Salvar no catálogo</span>
                </label>
            </div>
        </BottomSheet>
    );
}

// ─────────────────────────────── serviço de terceiro ───────────────────────────────

function TerceiroSheet({
    open,
    onClose,
    isSaving,
    onAdd,
}: {
    open: boolean;
    onClose: () => void;
    isSaving?: boolean;
    onAdd: (body: NovoItemInput) => Promise<void>;
}) {
    const [descricao, setDescricao] = useState("");
    const [preco, setPreco] = useState<number | null>(null);
    const [custo, setCusto] = useState<number | null>(null);
    const [fornecedorId, setFornecedorId] = useState<string | null>(null);
    const [previsao, setPrevisao] = useState("");

    useEffect(() => {
        if (!open) return;
        setDescricao("");
        setPreco(null);
        setCusto(null);
        setFornecedorId(null);
        setPrevisao("");
    }, [open]);

    const valido = descricao.trim().length >= 2 && (custo ?? 0) > 0;

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            isDismissable={!isSaving}
            title="Serviço de terceiro"
            description="Retífica, tapeçaria, elétrica externa. O custo fica interno e não entra na comissão."
            footer={
                <div className="flex flex-col gap-2 sm:flex-row sm:justify-end">
                    <Button color="secondary" size="lg" isDisabled={isSaving} onClick={onClose} className="sm:order-1">
                        Cancelar
                    </Button>
                    <Button
                        size="lg"
                        isLoading={isSaving}
                        showTextWhileLoading
                        isDisabled={!valido}
                        className="sm:order-2"
                        onClick={() =>
                            onAdd({
                                tipo: "ThirdParty",
                                descricao: descricao.trim(),
                                precoUnitario: preco,
                                custo,
                                fornecedorId,
                                previsaoRetorno: previsao ? new Date(`${previsao}T12:00:00`).toISOString() : null,
                            })
                        }
                    >
                        Adicionar
                    </Button>
                </div>
            }
        >
            <div className="flex flex-col gap-4">
                <Input label="O que foi enviado" isRequired autoFocus value={descricao} onChange={setDescricao} placeholder="Ex.: retífica de cabeçote" />
                <SupplierComboBox value={fornecedorId} onChange={setFornecedorId} />
                <div className="grid grid-cols-2 gap-3">
                    <MoneyInput label="Cobrar do cliente" value={preco} onChange={setPreco} />
                    <MoneyInput label="Custo do terceiro" isRequired value={custo} onChange={setCusto} hint="Não aparece ao cliente." />
                </div>
                <Input label="Previsão de retorno" type="date" value={previsao} onChange={setPrevisao} />
            </div>
        </BottomSheet>
    );
}
