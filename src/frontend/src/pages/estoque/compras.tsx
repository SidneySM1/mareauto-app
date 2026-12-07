// /estoque/compras · Compras · Dono, Gerente, Estoquista (TELAS §3.19; API §17; EST-03).
//
// Página própria e não aba porque o pedido de compra tem ciclo de vida (rascunho → enviado →
// recebido) e porque a CONFERÊNCIA DE CHEGADA é a operação mais cara do módulo: ela mexe no custo
// médio das peças e destrava OS paradas. Enfiar isso numa aba ao lado de "Saldos" esconderia o que
// tem mais consequência.
//
// O KPI "atrasadas" é o que faz a tela valer a abertura diária: pedido com previsão vencida é
// telefonema a fazer, não número a observar.
//
// Ações por linha seguem CONTEXTO §5.4: Receber e Enviar na linha (nunca as duas ao mesmo tempo — o
// ciclo não permite), o resto no menu, e **cancelar é destrutiva, então vive no menu**, em vermelho.
import { useEffect, useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { AlertCircle, Clock, PackageCheck, Plus, SearchLg, Send01, ShoppingCart01, XClose } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { PaginationCardDefault } from "@/components/application/pagination/pagination";
import { MobileList } from "@/components/application/table/mobile-list";
import { Table, TableCard } from "@/components/application/table/table";
import { CompraSheet } from "@/components/features/estoque/compra-sheet";
import { ReceberSheet } from "@/components/features/estoque/receber-sheet";
import { ContactActions } from "@/components/shared/contact-actions";
import { EmptyState, NoResults } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { type KpiItem, KpiStrip } from "@/components/shared/kpi-strip";
import { Can } from "@/components/shared/role-gate";
import { RowActions } from "@/components/shared/row-actions";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { errorMessage } from "@/lib/api";
import type { CompraItem, ComprasFiltro } from "@/lib/api/estoque";
import { estoqueApi, estoqueKeys } from "@/lib/api/estoque";
import type { PurchaseOrderStatus } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { COMPRAS_VAZIO, COMPRA_STATUS_COLORS, COMPRA_STATUS_DO_FILTRO, dataDePrevisao } from "@/lib/labels/estoque";
import { notify } from "@/lib/notify";
import { keepWithin } from "@/lib/query";
import { formatMoney } from "@/utils/money";
import { cx } from "@/utils/cx";

const TAMANHO_PAGINA = 20;
const TODOS = "todos";

const SITUACOES = [{ id: TODOS, label: "Todas as situações" }, ...COMPRA_STATUS_DO_FILTRO];

export default function ComprasPage() {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();

    const [situacao, setSituacao] = useState<string>(TODOS);
    const [busca, setBusca] = useState("");
    const [pagina, setPagina] = useState(1);
    const [editando, setEditando] = useState<CompraItem | null | undefined>(undefined);
    const [recebendo, setRecebendo] = useState<CompraItem | null>(null);

    const filtro = useMemo<ComprasFiltro>(
        () => ({
            status: situacao === TODOS ? null : (situacao as PurchaseOrderStatus),
            q: busca.trim() || undefined,
            page: pagina,
            pageSize: TAMANHO_PAGINA,
        }),
        [situacao, busca, pagina],
    );

    useEffect(() => setPagina(1), [situacao, busca]);

    const lista = useQuery({
        queryKey: estoqueKeys.compras(tenant?.id, filtro),
        queryFn: () => estoqueApi.compras(filtro),
        placeholderData: keepWithin(tenant?.id ?? null),
    });

    const itens = lista.data?.items ?? [];
    const resumo = lista.data?.resumo;
    const total = lista.data?.total ?? 0;
    const totalPaginas = Math.max(1, Math.ceil(total / TAMANHO_PAGINA));

    function recarregar() {
        queryClient.invalidateQueries({ queryKey: estoqueKeys.todas(tenant?.id) });
    }

    const enviar = useMutation({
        mutationFn: (compra: CompraItem) => estoqueApi.enviarCompra(compra.id),
        onSuccess: (c) => {
            recarregar();
            notify.success(`Pedido #${c.numero} enviado`, `${c.fornecedor} · ${c.previsaoRotulo}.`);
        },
        onError: (e) => notify.warning("Não deu para enviar", errorMessage(e)),
    });

    const cancelar = useMutation({
        mutationFn: (compra: CompraItem) => estoqueApi.cancelarCompra(compra.id, "Cancelado na tela de compras"),
        onSuccess: (c) => {
            recarregar();
            notify.success(`Pedido #${c.numero} cancelado`, "Nenhuma entrada foi lançada.");
        },
        onError: (e) => notify.warning("Não deu para cancelar", errorMessage(e)),
    });

    const kpis: KpiItem[] = [
        { key: "abertas", label: "Pedidos abertos", value: resumo?.abertas ?? 0, hint: "Rascunho, enviados e parciais", icon: ShoppingCart01 },
        {
            key: "atrasadas",
            label: "Atrasados",
            value: resumo?.atrasadas ?? 0,
            hint: resumo?.atrasadas ? "Previsão já passou: vale um telefonema" : "Nenhum atraso",
            icon: AlertCircle,
            tone: resumo?.atrasadas ? "error" : "success",
        },
        {
            key: "valor",
            label: "Comprometido",
            value: formatMoney(resumo?.totalAberto ?? 0),
            hint: "Total dos pedidos em aberto",
            icon: Clock,
        },
    ];

    function acoes(compra: CompraItem) {
        return (
            <RowActions
                menuLabel={`Mais ações do pedido #${compra.numero}`}
                acoes={[
                    {
                        chave: "receber",
                        rotulo: "Receber",
                        icone: PackageCheck,
                        isDisabled: !compra.podeReceber,
                        onAction: () => setRecebendo(compra),
                    },
                    {
                        chave: "enviar",
                        rotulo: "Enviar ao fornecedor",
                        icone: Send01,
                        isDisabled: !compra.podeEnviar,
                        isLoading: enviar.isPending && enviar.variables?.id === compra.id,
                        onAction: () => enviar.mutate(compra),
                    },
                    {
                        chave: "editar",
                        rotulo: "Editar itens",
                        soNoMenu: true,
                        isDisabled: !compra.podeEditar,
                        onAction: () => setEditando(compra),
                    },
                    {
                        chave: "os",
                        rotulo: compra.osNumero ? `Abrir OS #${compra.osNumero}` : "Sem OS ligada",
                        soNoMenu: true,
                        isDisabled: !compra.osId,
                        href: compra.osId ? `/os/${compra.osId}` : undefined,
                    },
                    {
                        chave: "cancelar",
                        rotulo: "Cancelar pedido",
                        icone: XClose,
                        destrutiva: true,
                        isDisabled: !compra.podeCancelar || cancelar.isPending,
                        onAction: () => cancelar.mutate(compra),
                    },
                ]}
            />
        );
    }

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
                <div className="flex flex-col gap-1">
                    <h1 className="text-display-xs font-semibold text-primary">Compras</h1>
                    <p className="text-md text-tertiary">
                        O que foi pedido a fornecedor, o que está atrasado e o que chegou. A chegada vira entrada no estoque.
                    </p>
                </div>
                <Can permission="estoque.comprar">
                    <Button size="md" color="primary" iconLeading={Plus} className="min-h-11" onClick={() => setEditando(null)}>
                        Pedido de compra
                    </Button>
                </Can>
            </header>

            <KpiStrip items={kpis} isLoading={lista.isPending} columns={3} />

            <div className="linha-de-filtros flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
                <Input
                    aria-label="Buscar por número do pedido, fornecedor ou item"
                    icon={SearchLg}
                    size="md"
                    type="search"
                    placeholder="Buscar pedido, fornecedor ou peça"
                    value={busca}
                    onChange={setBusca}
                    className="w-full sm:w-80"
                />
                <Select label="Situação" hideLabel options={SITUACOES} value={situacao} onChange={setSituacao} className="w-full sm:w-56" />
            </div>

            {lista.isError ? (
                <ErrorState error={lista.error} onRetry={() => lista.refetch()} isRetrying={lista.isFetching} />
            ) : lista.isPending ? (
                <SkeletonList count={4} variant="row" />
            ) : itens.length === 0 ? (
                busca.trim() || situacao !== TODOS ? (
                    <NoResults
                        onClear={() => {
                            setBusca("");
                            setSituacao(TODOS);
                        }}
                        description="Nenhum pedido de compra com estes filtros."
                    />
                ) : (
                    <EmptyState
                        icon={ShoppingCart01}
                        title={COMPRAS_VAZIO.title}
                        description={COMPRAS_VAZIO.description}
                        action={{ label: "Montar pedido de compra", onClick: () => setEditando(null) }}
                        secondary={{ label: "Ver o que falta repor", href: "/estoque?aba=reposicao" }}
                    />
                )
            ) : (
                <TableCard.Root>
                    <MobileList items={itens} getKey={(c) => c.id}>
                        {(compra) => (
                            <div className="flex w-full flex-col gap-2">
                                <div className="flex items-start justify-between gap-3">
                                    <div className="flex min-w-0 flex-col">
                                        <span className="font-medium text-primary">#{compra.numero} · {compra.fornecedor}</span>
                                        <span className={cx("text-xs", compra.atrasada ? "text-error-primary" : "text-quaternary")}>
                                            {compra.previsaoRotulo}
                                            {compra.osNumero ? ` · OS #${compra.osNumero}` : ""}
                                        </span>
                                    </div>
                                    <div className="flex shrink-0 flex-col items-end gap-1">
                                        <Badge type="pill-color" color={COMPRA_STATUS_COLORS[compra.status]} size="sm">
                                            {compra.statusRotulo}
                                        </Badge>
                                        <span className="font-semibold text-primary tabular-nums">{formatMoney(compra.total)}</span>
                                    </div>
                                </div>
                                <span className="text-xs text-tertiary">
                                    {compra.itens.length} item(ns) · {compra.recebidoPercent}% recebido
                                </span>
                                <div className="flex items-center justify-between gap-2">
                                    {/* Ligar e WhatsApp com o MESMO peso (CONTEXTO §5.4): é o que se
                                        faz com pedido atrasado. Sem telefone, o componente não renderiza. */}
                                    <ContactActions
                                        nome={compra.fornecedor}
                                        telefone={compra.fornecedorTelefone}
                                        temWhatsApp={compra.fornecedorTemWhatsApp}
                                        mensagem={`Olá! Sobre o nosso pedido #${compra.numero}: já tem previsão de entrega?`}
                                    />
                                    {acoes(compra)}
                                </div>
                            </div>
                        )}
                    </MobileList>

                    <div className="hidden md:block">
                        <Table aria-label="Pedidos de compra">
                            <Table.Header>
                                <Table.Head id="numero" label="Pedido" isRowHeader />
                                <Table.Head id="fornecedor" label="Fornecedor" className="w-full" />
                                <Table.Head id="previsao" label="Previsão" />
                                <Table.Head id="itens" label="Itens" />
                                <Table.Head id="recebido" label="Recebido" />
                                <Table.Head id="total" label="Total" />
                                <Table.Head id="situacao" label="Situação" />
                                <Table.Head id="acoes" label="" />
                            </Table.Header>
                            <Table.Body items={itens}>
                                {(compra: CompraItem) => (
                                    <Table.Row id={compra.id}>
                                        <Table.Cell className="font-medium text-primary tabular-nums">#{compra.numero}</Table.Cell>
                                        <Table.Cell>
                                            <div className="flex items-center gap-2">
                                                <div className="flex min-w-0 flex-col">
                                                    <span className="font-medium text-primary">{compra.fornecedor}</span>
                                                    {compra.osNumero && (
                                                        <span className="text-xs text-quaternary">OS #{compra.osNumero}</span>
                                                    )}
                                                </div>
                                                <ContactActions
                                                    nome={compra.fornecedor}
                                                    telefone={compra.fornecedorTelefone}
                                                    temWhatsApp={compra.fornecedorTemWhatsApp}
                                                    mensagem={`Olá! Sobre o nosso pedido #${compra.numero}: já tem previsão de entrega?`}
                                                />
                                            </div>
                                        </Table.Cell>
                                        <Table.Cell>
                                            <div className="flex flex-col">
                                                <span className="text-secondary tabular-nums">{dataDePrevisao(compra.previsao)}</span>
                                                <span className={cx("text-xs", compra.atrasada ? "text-error-primary" : "text-quaternary")}>
                                                    {compra.previsaoRotulo}
                                                </span>
                                            </div>
                                        </Table.Cell>
                                        <Table.Cell className="text-tertiary tabular-nums">{compra.itens.length}</Table.Cell>
                                        <Table.Cell className="text-secondary tabular-nums">{compra.recebidoPercent}%</Table.Cell>
                                        <Table.Cell className="font-semibold text-primary tabular-nums">{formatMoney(compra.total)}</Table.Cell>
                                        <Table.Cell>
                                            <Badge type="pill-color" color={COMPRA_STATUS_COLORS[compra.status]} size="sm">
                                                {compra.statusRotulo}
                                            </Badge>
                                        </Table.Cell>
                                        <Table.Cell>{acoes(compra)}</Table.Cell>
                                    </Table.Row>
                                )}
                            </Table.Body>
                        </Table>
                    </div>

                    {totalPaginas > 1 && <PaginationCardDefault page={pagina} total={totalPaginas} onPageChange={setPagina} />}
                </TableCard.Root>
            )}

            {/* `editando === undefined` = fechada; `null` = nova; objeto = editando aquele pedido. */}
            <CompraSheet open={editando !== undefined} onClose={() => setEditando(undefined)} compra={editando ?? null} />

            <ReceberSheet open={!!recebendo} onClose={() => setRecebendo(null)} compra={recebendo} />
        </div>
    );
}
