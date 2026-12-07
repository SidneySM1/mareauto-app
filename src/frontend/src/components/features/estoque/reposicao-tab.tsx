// Aba Reposição de `/estoque` (TELAS §3.19; EST-02). A pergunta da tela é uma só: "o que eu compro
// hoje?".
//
// A coluna que mais importa é "A caminho": o servidor já DESCONTA do sugerido o que está em pedido
// de compra aberto, porque comprar de novo o que já vem é o erro mais caro desta tela — gasta
// dinheiro, ocupa prateleira e não resolve o carro que está parado.
//
// "Carro parado" vem primeiro na ordem (do servidor) e em vermelho aqui: peça com pedido bloqueante
// aberto não é reposição de prateleira, é urgência.
//
// A ação é uma só: montar o pedido de compra com o que foi marcado. Seleção em massa com
// `Checkbox slot={null}` — dentro de `Table`/`GridList` o react-aria publica um CheckboxContext com
// o slot "selection", e um Checkbox sem slot declarado LANÇA e derruba a página.
import { useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { AlertTriangle, Package, ShoppingCart01 } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Checkbox } from "@/components/base/checkbox/checkbox";
import { MobileList } from "@/components/application/table/mobile-list";
import { Table, TableCard } from "@/components/application/table/table";
import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { Can } from "@/components/shared/role-gate";
import { SkeletonList } from "@/components/shared/skeleton-list";
import type { ReposicaoItem } from "@/lib/api/estoque";
import { estoqueApi, estoqueKeys } from "@/lib/api/estoque";
import { useAuth } from "@/lib/auth";
import { ESTOQUE_VAZIO, quantidadeDePeca } from "@/lib/labels/estoque";
import { formatMoney } from "@/utils/money";
import { cx } from "@/utils/cx";

export interface ReposicaoTabProps {
    /** Abre a gaveta de pedido de compra já com os itens sugeridos. */
    onComprar: (itens: ReposicaoItem[]) => void;
}

export function ReposicaoTab({ onComprar }: ReposicaoTabProps) {
    const { tenant } = useAuth();
    const [marcados, setMarcados] = useState<string[]>([]);

    const lista = useQuery({
        queryKey: estoqueKeys.reposicao(tenant?.id),
        queryFn: () => estoqueApi.reposicao(),
    });

    const itens = useMemo(() => lista.data ?? [], [lista.data]);
    const comprar = itens.filter((i) => marcados.includes(i.pecaId));
    const totalEstimado = comprar.reduce((soma, i) => soma + (i.custoEstimado ?? 0), 0);
    const urgentes = itens.filter((i) => i.temPedidoBloqueante).length;

    const marcaveis = itens.filter((i) => i.sugerido > 0);
    const todosMarcados = marcaveis.length > 0 && marcaveis.every((i) => marcados.includes(i.pecaId));

    function alternar(peca: ReposicaoItem, valor: boolean) {
        setMarcados((atual) => (valor ? [...new Set([...atual, peca.pecaId])] : atual.filter((id) => id !== peca.pecaId)));
    }

    function alternarTodos(valor: boolean) {
        setMarcados(valor ? marcaveis.map((i) => i.pecaId) : []);
    }

    return (
        <section className="flex flex-col gap-4">
            {urgentes > 0 && (
                <p className="flex items-start gap-2 rounded-xl bg-error-primary p-3 text-sm text-error-primary">
                    <AlertTriangle className="mt-0.5 size-4 shrink-0" />
                    <span>
                        {urgentes === 1 ? "1 peça está travando um carro" : `${urgentes} peças estão travando carros`} no pátio. Elas vêm primeiro
                        na lista.
                    </span>
                </p>
            )}

            {comprar.length > 0 && (
                <div className="sticky top-14 z-20 flex flex-wrap items-center justify-between gap-3 rounded-xl bg-brand-primary p-3 lg:top-0">
                    <span className="text-sm font-medium text-brand-secondary">
                        {comprar.length === 1 ? "1 peça selecionada" : `${comprar.length} peças selecionadas`}
                        {totalEstimado > 0 && ` · ${formatMoney(totalEstimado)} estimado`}
                    </span>
                    <div className="flex items-center gap-2">
                        <Button size="sm" color="link-gray" className="min-h-11" onClick={() => setMarcados([])}>
                            Limpar
                        </Button>
                        <Can permission="estoque.comprar">
                            <Button size="sm" color="primary" iconLeading={ShoppingCart01} className="min-h-11" onClick={() => onComprar(comprar)}>
                                Montar pedido de compra
                            </Button>
                        </Can>
                    </div>
                </div>
            )}

            {lista.isError ? (
                <ErrorState error={lista.error} onRetry={() => lista.refetch()} isRetrying={lista.isFetching} />
            ) : lista.isPending ? (
                <SkeletonList count={4} variant="row" />
            ) : itens.length === 0 ? (
                <EmptyState icon={Package} title={ESTOQUE_VAZIO.reposicao.title} description={ESTOQUE_VAZIO.reposicao.description} />
            ) : (
                <TableCard.Root>
                    <MobileList items={itens} getKey={(i) => i.pecaId}>
                        {(peca) => (
                            <div className="flex w-full items-start gap-3">
                                <Checkbox
                                    slot={null}
                                    aria-label={`Incluir ${peca.nome} no pedido de compra`}
                                    isSelected={marcados.includes(peca.pecaId)}
                                    isDisabled={peca.sugerido <= 0}
                                    onChange={(v) => alternar(peca, v)}
                                    className="mt-1"
                                />
                                <div className="flex min-w-0 flex-1 flex-col gap-1">
                                    <span className="font-medium text-primary">{peca.nome}</span>
                                    <span className="text-xs text-quaternary">
                                        {peca.sku}
                                        {peca.fornecedorPreferido ? ` · ${peca.fornecedorPreferido}` : ""}
                                    </span>
                                    <span className="text-sm text-tertiary tabular-nums">
                                        {quantidadeDePeca(peca.disponivel, peca.unidade)} disponível
                                        {peca.minimo ? ` · mínimo ${quantidadeDePeca(peca.minimo)}` : ""}
                                        {peca.emCompra > 0 ? ` · ${quantidadeDePeca(peca.emCompra)} a caminho` : ""}
                                    </span>
                                    {peca.temPedidoBloqueante && (
                                        <Badge type="pill-color" color="error" size="sm" className="self-start">
                                            Carro parado
                                        </Badge>
                                    )}
                                </div>
                                <div className="flex shrink-0 flex-col items-end">
                                    <span className="font-semibold text-primary tabular-nums">{peca.sugeridoRotulo}</span>
                                    {peca.custoEstimado !== null && (
                                        <span className="text-xs text-quaternary">{formatMoney(peca.custoEstimado)}</span>
                                    )}
                                </div>
                            </div>
                        )}
                    </MobileList>

                    <div className="hidden md:block">
                        <Table aria-label="Sugestão de reposição">
                            <Table.Header>
                                {/* O Checkbox vai em `children` porque `label` do Table.Head é texto;
                                    `textValue` dá o nome acessível à coluna. */}
                                <Table.Head id="selecao" textValue="Seleção">
                                    <Checkbox
                                        // `slot={null}` É OBRIGATÓRIO: Column e Cell do react-aria publicam
                                        // um CheckboxContext com o slot "selection" (a seleção nativa da
                                        // tabela), e um Checkbox dentro deles sem slot declarado LANÇA
                                        // "A slot prop is required" — a tela inteira fica em branco. A
                                        // seleção aqui é do estado desta aba (montar o pedido), não a da
                                        // tabela, então o certo é SAIR do contexto em vez de entrar no slot.
                                        slot={null}
                                        aria-label="Incluir todas as peças sugeridas no pedido de compra"
                                        isSelected={todosMarcados}
                                        isIndeterminate={!todosMarcados && marcados.length > 0}
                                        isDisabled={marcaveis.length === 0}
                                        onChange={alternarTodos}
                                    />
                                </Table.Head>
                                <Table.Head id="peca" label="Peça" isRowHeader className="w-full" />
                                <Table.Head id="disponivel" label="Disponível" />
                                <Table.Head id="minimo" label="Mínimo" />
                                <Table.Head id="caminho" label="A caminho" />
                                <Table.Head id="pedidos" label="Pedidos do pátio" />
                                <Table.Head id="sugerido" label="Comprar" />
                                <Table.Head id="custo" label="Estimado" />
                            </Table.Header>
                            <Table.Body items={itens}>
                                {(peca: ReposicaoItem) => (
                                    <Table.Row id={peca.pecaId}>
                                        <Table.Cell>
                                            <Checkbox
                                                slot={null}
                                                aria-label={`Incluir ${peca.nome} no pedido de compra`}
                                                isSelected={marcados.includes(peca.pecaId)}
                                                isDisabled={peca.sugerido <= 0}
                                                onChange={(v) => alternar(peca, v)}
                                            />
                                        </Table.Cell>
                                        <Table.Cell>
                                            <div className="flex flex-col">
                                                <span className="font-medium text-primary">{peca.nome}</span>
                                                <span className="text-xs text-quaternary">
                                                    {peca.sku}
                                                    {peca.fornecedorPreferido ? ` · ${peca.fornecedorPreferido}` : ""}
                                                </span>
                                            </div>
                                        </Table.Cell>
                                        <Table.Cell
                                            className={cx(
                                                "tabular-nums",
                                                peca.temPedidoBloqueante ? "font-semibold text-error-primary" : "text-secondary",
                                            )}
                                        >
                                            {quantidadeDePeca(peca.disponivel, peca.unidade)}
                                        </Table.Cell>
                                        <Table.Cell className="text-tertiary tabular-nums">
                                            {peca.minimo ? quantidadeDePeca(peca.minimo) : "—"}
                                        </Table.Cell>
                                        <Table.Cell className="text-tertiary tabular-nums">
                                            {peca.emCompra > 0 ? quantidadeDePeca(peca.emCompra) : "—"}
                                        </Table.Cell>
                                        <Table.Cell>
                                            {peca.pedidosAbertos === 0 ? (
                                                <span className="text-tertiary">—</span>
                                            ) : (
                                                <Badge type="pill-color" color={peca.temPedidoBloqueante ? "error" : "warning"} size="sm">
                                                    {peca.pedidosAbertos} {peca.temPedidoBloqueante ? "· carro parado" : "aberto(s)"}
                                                </Badge>
                                            )}
                                        </Table.Cell>
                                        <Table.Cell className="font-semibold text-primary tabular-nums">{peca.sugeridoRotulo}</Table.Cell>
                                        <Table.Cell className="text-secondary tabular-nums">
                                            {peca.custoEstimado === null ? "—" : formatMoney(peca.custoEstimado)}
                                        </Table.Cell>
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
