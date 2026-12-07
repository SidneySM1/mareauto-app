// Aba Pedidos de peça de `/estoque` (TELAS §3.19; EST-04) — a PRIMEIRA aba, e no celular a que
// abre por padrão: quem está nesta tela tem um carro esperando peça, não uma dúvida de saldo.
//
// Três decisões que vêm do balcão:
//
//   1. **Bloqueante em destaque, no topo.** O servidor já ordena (bloqueante primeiro, depois FIFO);
//      a tela repete o sinal com selo vermelho e uma faixa de aviso, porque "carro parado" é a única
//      informação que muda a ordem do que a pessoa faz agora.
//   2. **"Precisa comprar" é um estado, não um erro.** Pedido de peça do catálogo sem disponível não
//      mostra botão "Separar" quebrado: mostra "Comprar" apontando para a aba Reposição. A regra de
//      disponibilidade vem do servidor (`podeSeparar`/`precisaComprar`), não é recalculada aqui.
//   3. **Cancelar é destrutiva e vive no menu** (CONTEXTO §5.4): separar e entregar ficam na linha.
import { useState } from "react";
import { useNavigate } from "react-router";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { AlertTriangle, Check, Package, ShoppingCart01, XClose } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { MobileList } from "@/components/application/table/mobile-list";
import { Table, TableCard } from "@/components/application/table/table";
import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { FilterBar } from "@/components/shared/filter-bar";
import { PlateBadge } from "@/components/shared/plate-badge";
import { RowActions } from "@/components/shared/row-actions";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { errorMessage } from "@/lib/api";
import type { PedidoDeEstoqueItem, PedidosFiltro } from "@/lib/api/estoque";
import { estoqueApi, estoqueKeys } from "@/lib/api/estoque";
import type { PartRequestStatus } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { PART_REQUEST_STATUS_COLORS } from "@/lib/labels/execucao";
import { ESTOQUE_VAZIO, dataDePrevisao, quantidadeDePeca } from "@/lib/labels/estoque";
import { notify } from "@/lib/notify";
import { keepWithin } from "@/lib/query";
import { cx } from "@/utils/cx";

const TODOS = "todos";

/** Situações da fila. "Em aberto" (sem status) é o padrão: é o que interessa a quem separa peça. */
const SITUACOES: { id: string; label: string }[] = [
    { id: TODOS, label: "Em aberto" },
    { id: "Requested", label: "Pedidas" },
    { id: "Picked", label: "Separadas" },
    { id: "Delivered", label: "Entregues" },
    { id: "Cancelled", label: "Canceladas" },
];

export function PedidosTab() {
    const { tenant } = useAuth();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const [situacao, setSituacao] = useState<string>(TODOS);

    const filtro: PedidosFiltro = { status: situacao === TODOS ? null : (situacao as PartRequestStatus), pageSize: 50 };

    const lista = useQuery({
        queryKey: estoqueKeys.pedidos(tenant?.id, filtro),
        queryFn: () => estoqueApi.pedidos(filtro),
        placeholderData: keepWithin(tenant?.id ?? null),
    });

    const itens = lista.data?.items ?? [];

    function recarregar() {
        queryClient.invalidateQueries({ queryKey: estoqueKeys.todas(tenant?.id) });
    }

    const separar = useMutation({
        mutationFn: (pedido: PedidoDeEstoqueItem) => estoqueApi.separarPedido(pedido.id),
        onSuccess: (r) => {
            recarregar();
            notify.success("Peça separada", r.movimento ? "Reservada para esta OS." : "Pedido marcado como separado.");
        },
        onError: (e) => notify.warning("Não deu para separar", errorMessage(e)),
    });

    const entregar = useMutation({
        mutationFn: (pedido: PedidoDeEstoqueItem) => estoqueApi.entregarPedido(pedido.id),
        onSuccess: (r) => {
            recarregar();
            // `transicao` só vem quando era o último pedido bloqueante: a OS saiu de "aguardando peças".
            if (r.transicao) notify.success("Peça entregue", "A OS voltou para execução e o mecânico foi avisado.");
            else notify.success("Peça entregue", "Baixa lançada no estoque.");
        },
        onError: (e) => notify.warning("Não deu para entregar", errorMessage(e)),
    });

    const cancelar = useMutation({
        mutationFn: (pedido: PedidoDeEstoqueItem) => estoqueApi.cancelarPedido(pedido.id),
        onSuccess: () => {
            recarregar();
            // A OS continua parada de propósito (regra do módulo Pátio): alguém tem de decidir.
            notify.success("Pedido cancelado", "A reserva foi liberada. A OS continua aguardando peças.");
        },
        onError: (e) => notify.warning("Não deu para cancelar", errorMessage(e)),
    });

    function ocupado(id: string) {
        return (
            (separar.isPending && separar.variables?.id === id) ||
            (entregar.isPending && entregar.variables?.id === id) ||
            (cancelar.isPending && cancelar.variables?.id === id)
        );
    }

    function acoes(pedido: PedidoDeEstoqueItem) {
        const encerrado = pedido.status === "Delivered" || pedido.status === "Cancelled";
        return (
            <RowActions
                menuLabel={`Mais ações do pedido de ${pedido.descricao}`}
                acoes={[
                    {
                        chave: "separar",
                        rotulo: "Separar",
                        icone: Package,
                        isDisabled: encerrado || !pedido.podeSeparar,
                        isLoading: separar.isPending && separar.variables?.id === pedido.id,
                        onAction: () => separar.mutate(pedido),
                    },
                    {
                        chave: "entregar",
                        rotulo: "Entregar",
                        icone: Check,
                        isDisabled: encerrado || !pedido.podeEntregar,
                        isLoading: entregar.isPending && entregar.variables?.id === pedido.id,
                        onAction: () => entregar.mutate(pedido),
                    },
                    {
                        chave: "comprar",
                        rotulo: "Comprar",
                        icone: ShoppingCart01,
                        soNoMenu: true,
                        isDisabled: encerrado,
                        onAction: () => navigate("/estoque?aba=reposicao"),
                    },
                    {
                        chave: "os",
                        rotulo: pedido.osNumero ? `Abrir OS #${pedido.osNumero}` : "Abrir a OS",
                        soNoMenu: true,
                        onAction: () => navigate(`/os/${pedido.osId}`),
                    },
                    {
                        chave: "cancelar",
                        rotulo: "Cancelar pedido",
                        icone: XClose,
                        destrutiva: true,
                        isDisabled: encerrado || ocupado(pedido.id),
                        onAction: () => cancelar.mutate(pedido),
                    },
                ]}
            />
        );
    }

    const bloqueantes = itens.filter((p) => p.bloqueante && p.status !== "Delivered" && p.status !== "Cancelled").length;

    return (
        <section className="flex flex-col gap-4">
            <FilterBar
                aria-label="Situação do pedido de peça"
                variant="tabs"
                options={SITUACOES}
                value={situacao}
                onChange={setSituacao}
            />

            {bloqueantes > 0 && (
                <p className="flex items-start gap-2 rounded-xl bg-error-primary p-3 text-sm text-error-primary">
                    <AlertTriangle className="mt-0.5 size-4 shrink-0" />
                    <span>
                        {bloqueantes === 1 ? "1 carro está parado" : `${bloqueantes} carros estão parados`} esperando peça. Estes vêm primeiro na
                        fila.
                    </span>
                </p>
            )}

            {lista.isError ? (
                <ErrorState error={lista.error} onRetry={() => lista.refetch()} isRetrying={lista.isFetching} />
            ) : lista.isPending ? (
                <SkeletonList count={4} variant="row" />
            ) : itens.length === 0 ? (
                <EmptyState icon={Package} title={ESTOQUE_VAZIO.pedidos.title} description={ESTOQUE_VAZIO.pedidos.description} />
            ) : (
                <TableCard.Root>
                    {/* Celular: cards. Desktop: tabela (TELAS §3.19). */}
                    <MobileList items={itens} getKey={(p) => p.id}>
                        {(pedido) => (
                            <div className="flex w-full flex-col gap-2">
                                <div className="flex items-start justify-between gap-3">
                                    <div className="flex min-w-0 flex-col gap-1">
                                        <span className="font-medium text-primary">{pedido.descricao}</span>
                                        <span className="text-sm text-tertiary">
                                            {/* O rótulo já vem formatado do servidor, com a unidade da peça. */}
                                            {pedido.quantidadeRotulo}
                                            {pedido.osNumero ? ` · OS #${pedido.osNumero}` : ""}
                                        </span>
                                    </div>
                                    <div className="flex shrink-0 flex-col items-end gap-1">
                                        {pedido.bloqueante && (
                                            <Badge type="pill-color" color="error" size="sm">
                                                Carro parado
                                            </Badge>
                                        )}
                                        <Badge type="pill-color" color={PART_REQUEST_STATUS_COLORS[pedido.status]} size="sm">
                                            {pedido.statusRotulo}
                                        </Badge>
                                    </div>
                                </div>

                                <div className="flex flex-wrap items-center gap-2 text-xs text-quaternary">
                                    {pedido.placa && <PlateBadge plate={pedido.placa} size="sm" />}
                                    {pedido.veiculo && <span>{pedido.veiculo}</span>}
                                    {pedido.cliente && <span>· {pedido.cliente}</span>}
                                </div>

                                <SaldoDoPedido pedido={pedido} />

                                <div className="flex justify-end">{acoes(pedido)}</div>
                            </div>
                        )}
                    </MobileList>

                    <div className="hidden md:block">
                        <Table aria-label="Pedidos de peça">
                            <Table.Header>
                                <Table.Head id="peca" label="Peça" isRowHeader />
                                <Table.Head id="os" label="OS / veículo" className="w-full" />
                                <Table.Head id="qtd" label="Quantidade" />
                                <Table.Head id="saldo" label="Estoque" />
                                <Table.Head id="situacao" label="Situação" />
                                <Table.Head id="acoes" label="" />
                            </Table.Header>
                            <Table.Body items={itens}>
                                {(pedido: PedidoDeEstoqueItem) => (
                                    <Table.Row id={pedido.id}>
                                        <Table.Cell>
                                            <div className="flex flex-col">
                                                <span className="font-medium text-primary">{pedido.descricao}</span>
                                                <span className="text-xs text-quaternary">
                                                    {pedido.pecaSku ?? "Fora do catálogo"}
                                                    {pedido.previsao ? ` · ${dataDePrevisao(pedido.previsao)}` : ""}
                                                </span>
                                            </div>
                                        </Table.Cell>
                                        <Table.Cell>
                                            <div className="flex flex-col gap-1">
                                                <span className="text-secondary tabular-nums">
                                                    {pedido.osNumero ? `#${pedido.osNumero}` : "—"}
                                                    {pedido.cliente ? ` · ${pedido.cliente}` : ""}
                                                </span>
                                                <span className="flex items-center gap-1.5 text-xs text-quaternary">
                                                    {pedido.placa && <PlateBadge plate={pedido.placa} size="sm" />}
                                                    {pedido.veiculo}
                                                </span>
                                            </div>
                                        </Table.Cell>
                                        <Table.Cell className="tabular-nums">{pedido.quantidadeRotulo}</Table.Cell>
                                        <Table.Cell>
                                            <SaldoDoPedido pedido={pedido} />
                                        </Table.Cell>
                                        <Table.Cell>
                                            <div className="flex flex-col items-start gap-1">
                                                <Badge type="pill-color" color={PART_REQUEST_STATUS_COLORS[pedido.status]} size="sm">
                                                    {pedido.statusRotulo}
                                                </Badge>
                                                {pedido.bloqueante && (
                                                    <Badge type="pill-color" color="error" size="sm">
                                                        Carro parado
                                                    </Badge>
                                                )}
                                            </div>
                                        </Table.Cell>
                                        <Table.Cell>{acoes(pedido)}</Table.Cell>
                                    </Table.Row>
                                )}
                            </Table.Body>
                        </Table>
                    </div>
                </TableCard.Root>
            )}
        </section>
    );
}

/** Saldo da peça do pedido, ou o aviso de que precisa comprar. Texto livre não tem saldo. */
function SaldoDoPedido({ pedido }: { pedido: PedidoDeEstoqueItem }) {
    if (pedido.pecaId === null) return <span className="text-xs text-quaternary">Fora do catálogo</span>;

    return (
        <div className="flex flex-col">
            <span className={cx("text-sm tabular-nums", pedido.precisaComprar ? "font-semibold text-error-primary" : "text-secondary")}>
                {quantidadeDePeca(pedido.disponivel)} disponível
            </span>
            {pedido.reservado > 0 && <span className="text-xs text-quaternary">{quantidadeDePeca(pedido.reservado)} reservado aqui</span>}
            {pedido.precisaComprar && <span className="text-xs text-error-primary">Precisa comprar</span>}
        </div>
    );
}
