// /financeiro/receber · A receber · Dono, Gerente, Financeiro (TELAS §3.20; API §18; FIN-03).
//
// Painel de inadimplência. A pergunta é "quem eu ligo hoje?", então: o filtro abre em "Em aberto", a
// lista ordena pelo vencimento mais antigo (o servidor já devolve assim) e cada linha traz as duas
// ações do telefonema — **Quitar** (recebi agora) e **Cobrar** (manda a mensagem amigável).
//
// O contador de avisos aparece na linha de propósito: a regra manda no máximo 2 avisos automáticos
// (FIN-03), e quem está ligando precisa saber se o cliente já recebeu dois ou nenhum.
import { useEffect, useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { MessageCircle01, SearchLg, Wallet02 } from "@untitledui/icons";
import { useNavigate, useSearchParams } from "react-router";
import { PaginationCardDefault } from "@/components/application/pagination/pagination";
import { MobileList } from "@/components/application/table/mobile-list";
import { Table, TableCard } from "@/components/application/table/table";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { AbasDoFinanceiro } from "@/components/features/financeiro/abas";
import { QuitarSheet } from "@/components/features/financeiro/quitar-sheet";
import { EmptyState, NoResults } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { FilterBar } from "@/components/shared/filter-bar";
import { type KpiItem, KpiStrip } from "@/components/shared/kpi-strip";
import { Can } from "@/components/shared/role-gate";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { errorMessage } from "@/lib/api";
import type { ParcelaItem } from "@/lib/api/financeiro";
import { financeiroApi, financeiroKeys } from "@/lib/api/financeiro";
import { useAuth } from "@/lib/auth";
import {
    FILTROS_DE_RECEBER,
    type FiltroDeReceber,
    PARCELA_STATUS_COLORS,
    STATUS_DO_FILTRO,
    dataDeVencimento,
    tomDoVencimentoDaParcela,
} from "@/lib/labels/financeiro";
import { notify } from "@/lib/notify";
import { keepWithin } from "@/lib/query";
import { cx } from "@/utils/cx";
import { formatMoney } from "@/utils/money";

const TAMANHO_PAGINA = 20;

const TOM_DO_VENCIMENTO = {
    default: "text-tertiary",
    warning: "font-medium text-warning-primary",
    error: "font-medium text-error-primary",
} as const;

export default function ReceberPage() {
    const { tenant } = useAuth();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const [params, setParams] = useSearchParams();

    const filtroDaUrl = params.get("filtro");
    const filtro: FiltroDeReceber = FILTROS_DE_RECEBER.some((f) => f.id === filtroDaUrl) ? (filtroDaUrl as FiltroDeReceber) : "abertas";

    const [busca, setBusca] = useState("");
    const [pagina, setPagina] = useState(1);
    const [emQuitacao, setEmQuitacao] = useState<ParcelaItem | null>(null);

    const consultaFiltro = useMemo(
        () => ({
            status: STATUS_DO_FILTRO[filtro],
            // `undefined` e não `null`: `q` é opcional em PageParams e o buildQuery omite os dois,
            // mas o tipo da fundação é `string | undefined` — manter igual evita cast na chamada.
            q: busca.trim() || undefined,
            page: pagina,
            pageSize: TAMANHO_PAGINA,
        }),
        [filtro, busca, pagina],
    );

    // Trocar filtro ou busca volta para a primeira página (senão a página 3 vem vazia).
    useEffect(() => setPagina(1), [filtro, busca]);

    const lista = useQuery({
        queryKey: financeiroKeys.receber(tenant?.id, consultaFiltro),
        queryFn: () => financeiroApi.listarParcelas(consultaFiltro),
        placeholderData: keepWithin(tenant?.id ?? null),
    });

    const cobrar = useMutation({
        mutationFn: (parcela: ParcelaItem) => financeiroApi.cobrar(parcela.id),
        onSuccess: (parcela) => {
            queryClient.invalidateQueries({ queryKey: financeiroKeys.todas(tenant?.id) });
            notify.success("Cobrança enviada", `${parcela.cliente} recebe a mensagem na próxima janela de envio.`);
        },
        onError: (e) => notify.warning("Não deu para cobrar", errorMessage(e)),
    });

    const itens = lista.data?.items ?? [];
    const total = lista.data?.total ?? 0;
    const totalPaginas = Math.max(1, Math.ceil(total / TAMANHO_PAGINA));
    const temFiltro = filtro !== "abertas" || !!busca.trim();

    const kpis: KpiItem[] = [
        { key: "aberto", label: "Em aberto", value: formatMoney(lista.data?.totalEmAberto ?? 0), hint: "No recorte atual" },
        {
            key: "vencido",
            label: "Vencido",
            value: formatMoney(lista.data?.totalVencido ?? 0),
            hint: lista.data?.vencidas ? `${lista.data.vencidas} parcela(s)` : "Nada em atraso",
            tone: lista.data?.totalVencido ? "error" : "success",
        },
    ];

    function trocarFiltro(id: string) {
        const proximo = new URLSearchParams(params);
        if (id === "abertas") proximo.delete("filtro");
        else proximo.set("filtro", id);
        setParams(proximo, { replace: true });
    }

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-col gap-1">
                <h1 className="text-display-xs font-semibold text-primary">A receber</h1>
                <p className="text-md text-tertiary">Parcelas combinadas na entrega, com a baixa e a cobrança amigável.</p>
            </header>

            <AbasDoFinanceiro atual="receber" />

            <KpiStrip items={kpis} isLoading={lista.isPending} columns={2} />

            <FilterBar
                aria-label="Situação das parcelas"
                options={FILTROS_DE_RECEBER.map((f) => ({ id: f.id, label: f.label }))}
                value={filtro}
                onChange={trocarFiltro}
            >
                <Input
                    aria-label="Buscar por cliente"
                    icon={SearchLg}
                    size="sm"
                    placeholder="Buscar cliente"
                    value={busca}
                    onChange={setBusca}
                    className="sm:w-64"
                />
            </FilterBar>

            {lista.isError && <ErrorState error={lista.error} onRetry={() => lista.refetch()} isRetrying={lista.isFetching} />}

            {lista.isPending && <SkeletonList count={4} variant="row" />}

            {lista.isSuccess && itens.length === 0 && temFiltro && (
                <NoResults
                    description="Nenhuma parcela com estes filtros."
                    onClear={() => {
                        trocarFiltro("abertas");
                        setBusca("");
                    }}
                />
            )}

            {lista.isSuccess && itens.length === 0 && !temFiltro && (
                <EmptyState
                    icon={Wallet02}
                    title="Nada a receber"
                    description='As parcelas aparecem aqui quando alguém usa "Pagar depois" na entrega. Sem nada em aberto, o pátio está em dia.'
                />
            )}

            {itens.length > 0 && (
                <TableCard.Root>
                    <MobileList items={itens} getKey={(p) => p.id}>
                        {(parcela) => (
                            <ParcelaCard
                                parcela={parcela}
                                onQuitar={setEmQuitacao}
                                onCobrar={(p) => cobrar.mutate(p)}
                                cobrando={cobrar.isPending && cobrar.variables?.id === parcela.id}
                                onAbrirOs={(p) => navigate(`/os/${p.osId}?aba=financeiro`)}
                            />
                        )}
                    </MobileList>

                    <div className="hidden md:block">
                        <Table aria-label="Parcelas a receber">
                            <Table.Header>
                                <Table.Head id="cliente" label="Cliente" isRowHeader />
                                <Table.Head id="os" label="OS" />
                                <Table.Head id="parcela" label="Parcela" />
                                <Table.Head id="vencimento" label="Vencimento" className="w-full" />
                                <Table.Head id="valor" label="Valor" />
                                <Table.Head id="situacao" label="Situação" />
                                <Table.Head id="acoes" label="" />
                            </Table.Header>
                            <Table.Body items={itens}>
                                {(parcela: ParcelaItem) => (
                                    <Table.Row id={parcela.id}>
                                        <Table.Cell>
                                            <div className="flex flex-col">
                                                <span className="font-medium text-primary">{parcela.cliente}</span>
                                                <span className="text-xs text-quaternary">{parcela.telefone ?? parcela.telefoneMascarado}</span>
                                            </div>
                                        </Table.Cell>
                                        <Table.Cell className="tabular-nums">
                                            <Button
                                                size="sm"
                                                color="link-gray"
                                                className="min-h-11"
                                                onClick={() => navigate(`/os/${parcela.osId}?aba=financeiro`)}
                                            >
                                                #{parcela.osNumero}
                                            </Button>
                                        </Table.Cell>
                                        <Table.Cell className="text-tertiary">{parcela.rotulo}</Table.Cell>
                                        <Table.Cell>
                                            <div className="flex flex-col">
                                                <span className="text-secondary tabular-nums">{dataDeVencimento(parcela.vencimento)}</span>
                                                <span className={cx("text-xs", TOM_DO_VENCIMENTO[tomDoVencimentoDaParcela(parcela.diasDeAtraso)])}>
                                                    {parcela.vencimentoRotulo}
                                                    {parcela.avisosEnviados > 0 && ` · ${parcela.avisosEnviados} aviso(s)`}
                                                </span>
                                            </div>
                                        </Table.Cell>
                                        <Table.Cell>
                                            <div className="flex flex-col">
                                                <span className="font-semibold text-primary tabular-nums">{formatMoney(parcela.saldo || parcela.valor)}</span>
                                                {parcela.pago > 0 && parcela.saldo > 0 && (
                                                    <span className="text-xs text-quaternary">de {formatMoney(parcela.valor)}</span>
                                                )}
                                            </div>
                                        </Table.Cell>
                                        <Table.Cell>
                                            <Badge type="pill-color" color={PARCELA_STATUS_COLORS[parcela.status]} size="sm">
                                                {parcela.statusRotulo}
                                            </Badge>
                                        </Table.Cell>
                                        <Table.Cell>
                                            <div className="flex justify-end gap-1">
                                                {parcela.saldo > 0 && parcela.status !== "Cancelled" && (
                                                    <Can permission="financeiro.receber">
                                                        <Button
                                                            size="sm"
                                                            color="secondary"
                                                            className="min-h-11"
                                                            iconLeading={Wallet02}
                                                            onClick={() => setEmQuitacao(parcela)}
                                                        >
                                                            Quitar
                                                        </Button>
                                                    </Can>
                                                )}
                                                {parcela.podeCobrar && (
                                                    <Can permission="financeiro.receber">
                                                        <Button
                                                            size="sm"
                                                            color="link-color"
                                                            className="min-h-11"
                                                            iconLeading={MessageCircle01}
                                                            isLoading={cobrar.isPending && cobrar.variables?.id === parcela.id}
                                                            onClick={() => cobrar.mutate(parcela)}
                                                        >
                                                            Cobrar
                                                        </Button>
                                                    </Can>
                                                )}
                                            </div>
                                        </Table.Cell>
                                    </Table.Row>
                                )}
                            </Table.Body>
                        </Table>
                    </div>

                    {totalPaginas > 1 && <PaginationCardDefault page={pagina} total={totalPaginas} onPageChange={setPagina} />}
                </TableCard.Root>
            )}

            {itens.length > 0 && (
                <p className="text-sm text-tertiary" aria-live="polite">
                    {total === 1 ? "1 parcela" : `${total.toLocaleString("pt-BR")} parcelas`}
                    {lista.isFetching && " · atualizando…"}
                </p>
            )}

            <QuitarSheet parcela={emQuitacao} open={!!emQuitacao} onClose={() => setEmQuitacao(null)} />
        </div>
    );
}

/** Linha no celular: o mesmo conteúdo da tabela, empilhado, com os dois botões em alvo de 44 px. */
function ParcelaCard({
    parcela,
    onQuitar,
    onCobrar,
    cobrando,
    onAbrirOs,
}: {
    parcela: ParcelaItem;
    onQuitar: (p: ParcelaItem) => void;
    onCobrar: (p: ParcelaItem) => void;
    cobrando: boolean;
    onAbrirOs: (p: ParcelaItem) => void;
}) {
    return (
        <div className="flex w-full flex-col gap-3 p-1">
            <div className="flex items-start justify-between gap-3">
                <div className="flex min-w-0 flex-col">
                    <span className="truncate font-medium text-primary">{parcela.cliente}</span>
                    <button type="button" className="self-start text-xs text-brand-secondary" onClick={() => onAbrirOs(parcela)}>
                        OS #{parcela.osNumero} · {parcela.rotulo}
                    </button>
                </div>
                <Badge type="pill-color" color={PARCELA_STATUS_COLORS[parcela.status]} size="sm">
                    {parcela.statusRotulo}
                </Badge>
            </div>

            <div className="flex items-end justify-between gap-3">
                <div className="flex flex-col">
                    <span className="text-xl font-semibold text-primary tabular-nums">{formatMoney(parcela.saldo || parcela.valor)}</span>
                    <span className={cx("text-xs", TOM_DO_VENCIMENTO[tomDoVencimentoDaParcela(parcela.diasDeAtraso)])}>
                        {dataDeVencimento(parcela.vencimento)} · {parcela.vencimentoRotulo}
                    </span>
                </div>
            </div>

            <div className="flex gap-2">
                {parcela.saldo > 0 && parcela.status !== "Cancelled" && (
                    <Can permission="financeiro.receber">
                        <Button size="md" color="secondary" className="min-h-11 flex-1" iconLeading={Wallet02} onClick={() => onQuitar(parcela)}>
                            Quitar
                        </Button>
                    </Can>
                )}
                {parcela.podeCobrar && (
                    <Can permission="financeiro.receber">
                        <Button
                            size="md"
                            color="tertiary"
                            className="min-h-11 flex-1"
                            iconLeading={MessageCircle01}
                            isLoading={cobrando}
                            onClick={() => onCobrar(parcela)}
                        >
                            Cobrar
                        </Button>
                    </Can>
                )}
            </div>
        </div>
    );
}
