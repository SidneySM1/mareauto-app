// Aba Movimentos de `/estoque` (TELAS §3.19; EST-01). É o livro-caixa das peças: imutável, do mais
// recente ao mais antigo.
//
// A coluna "Saldo depois" é a razão de a tabela existir. Recalcular o saldo somando os movimentos dá
// o mesmo número enquanto tudo está certo — e no dia em que der diferença, é esta coluna que mostra
// ONDE a conta descolou. Por isso ela é gravada no movimento e exibida aqui, e não calculada na tela.
//
// Sem ação por linha: movimento não se edita nem se apaga. Corrigir é lançar um ajuste, e o botão
// para isso é o "Movimentar" da aba Saldos.
import { useEffect, useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Clock, FilterLines } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Select } from "@/components/base/select/select";
import { PaginationCardDefault } from "@/components/application/pagination/pagination";
import { MobileList } from "@/components/application/table/mobile-list";
import { Table, TableCard } from "@/components/application/table/table";
import { EmptyState, NoResults } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { SkeletonList } from "@/components/shared/skeleton-list";
import type { MovimentoItem, MovimentosFiltro } from "@/lib/api/estoque";
import { estoqueApi, estoqueKeys } from "@/lib/api/estoque";
import type { StockMovementType } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import {
    ESTOQUE_VAZIO,
    MOVIMENTO_TIPO_COLORS,
    MOVIMENTO_TIPO_LABELS,
    dataDeEstoque,
    dataHoraDeMovimento,
    quantidadeComSinal,
    quantidadeDePeca,
} from "@/lib/labels/estoque";
import { keepWithin } from "@/lib/query";
import { formatMoney } from "@/utils/money";

const TAMANHO_PAGINA = 20;
const TODOS = "todos";

const TIPOS = [
    { id: TODOS, label: "Todos os tipos" },
    ...(Object.keys(MOVIMENTO_TIPO_LABELS) as StockMovementType[]).map((t) => ({ id: t, label: MOVIMENTO_TIPO_LABELS[t] })),
];

/** Períodos do filtro. "Tudo" por último: o extrato inteiro é consulta de conferência, não do dia. */
const PERIODOS = [
    { id: "7", label: "Últimos 7 dias" },
    { id: "30", label: "Últimos 30 dias" },
    { id: "90", label: "Últimos 90 dias" },
    { id: TODOS, label: "Tudo" },
];

export interface MovimentosTabProps {
    /** Vem da URL (`?pecaId=`), para o "Histórico" da aba Saldos cair já filtrado nesta peça. */
    pecaId?: string | null;
    onLimparPeca: () => void;
}

export function MovimentosTab({ pecaId, onLimparPeca }: MovimentosTabProps) {
    const { tenant } = useAuth();
    const [tipo, setTipo] = useState<string>(TODOS);
    const [periodo, setPeriodo] = useState<string>("30");
    const [pagina, setPagina] = useState(1);

    const filtro = useMemo<MovimentosFiltro>(
        () => ({
            pecaId: pecaId ?? null,
            tipo: tipo === TODOS ? null : (tipo as StockMovementType),
            de: periodo === TODOS ? null : dataDeEstoque(-Number(periodo)),
            page: pagina,
            pageSize: TAMANHO_PAGINA,
        }),
        [pecaId, tipo, periodo, pagina],
    );

    // Trocar filtro volta para a primeira página (senão a página 3 de um recorte novo vem vazia).
    useEffect(() => setPagina(1), [pecaId, tipo, periodo]);

    const lista = useQuery({
        queryKey: estoqueKeys.movimentos(tenant?.id, filtro),
        queryFn: () => estoqueApi.movimentos(filtro),
        placeholderData: keepWithin(tenant?.id ?? null),
    });

    const itens = lista.data?.items ?? [];
    const total = lista.data?.total ?? 0;
    const totalPaginas = Math.max(1, Math.ceil(total / TAMANHO_PAGINA));
    const temFiltro = tipo !== TODOS || periodo !== "30" || !!pecaId;

    return (
        <section className="flex flex-col gap-4">
            <div className="linha-de-filtros flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
                <div className="flex flex-wrap items-center gap-2">
                    <Select
                        label="Tipo de movimento"
                        hideLabel
                        options={TIPOS}
                        value={tipo}
                        onChange={setTipo}
                        className="w-full sm:w-52"
                    />
                    <Select label="Período" hideLabel options={PERIODOS} value={periodo} onChange={setPeriodo} className="w-full sm:w-44" />
                </div>
                {pecaId && (
                    <Button size="md" color="secondary" iconLeading={FilterLines} onClick={onLimparPeca}>
                        Ver todas as peças
                    </Button>
                )}
            </div>

            {lista.isError ? (
                <ErrorState error={lista.error} onRetry={() => lista.refetch()} isRetrying={lista.isFetching} />
            ) : lista.isPending ? (
                <SkeletonList count={6} variant="row" />
            ) : itens.length === 0 ? (
                temFiltro ? (
                    <NoResults
                        onClear={() => {
                            setTipo(TODOS);
                            setPeriodo("30");
                            onLimparPeca();
                        }}
                        description="Nenhum movimento com estes filtros."
                    />
                ) : (
                    <EmptyState icon={Clock} title={ESTOQUE_VAZIO.movimentos.title} description={ESTOQUE_VAZIO.movimentos.description} />
                )
            ) : (
                <TableCard.Root>
                    <MobileList items={itens} getKey={(m) => m.id}>
                        {(m) => (
                            <div className="flex w-full items-start justify-between gap-3">
                                <div className="flex min-w-0 flex-col gap-1">
                                    <span className="font-medium text-primary">{m.pecaNome}</span>
                                    <span className="text-xs text-quaternary">
                                        {dataHoraDeMovimento(m.criadoEm)}
                                        {m.atorNome ? ` · ${m.atorNome}` : ""}
                                    </span>
                                    {m.motivo && <span className="text-xs text-tertiary">{m.motivo}</span>}
                                </div>
                                <div className="flex shrink-0 flex-col items-end gap-1">
                                    <Badge type="pill-color" color={MOVIMENTO_TIPO_COLORS[m.tipo]} size="sm">
                                        {m.tipoRotulo}
                                    </Badge>
                                    <span className="font-semibold text-primary tabular-nums">
                                        {quantidadeComSinal(m.tipo, m.quantidade, m.unidade)}
                                    </span>
                                    <span className="text-xs text-quaternary tabular-nums">
                                        saldo {quantidadeDePeca(m.saldoDepois, m.unidade)}
                                    </span>
                                </div>
                            </div>
                        )}
                    </MobileList>

                    <div className="hidden md:block">
                        <Table aria-label="Movimentos de estoque">
                            <Table.Header>
                                <Table.Head id="quando" label="Quando" isRowHeader />
                                <Table.Head id="peca" label="Peça" className="w-full" />
                                <Table.Head id="tipo" label="Tipo" />
                                <Table.Head id="qtd" label="Quantidade" />
                                <Table.Head id="custo" label="Custo unit." />
                                <Table.Head id="saldo" label="Saldo depois" />
                                <Table.Head id="motivo" label="Motivo" />
                            </Table.Header>
                            <Table.Body items={itens}>
                                {(m: MovimentoItem) => (
                                    <Table.Row id={m.id}>
                                        <Table.Cell>
                                            <div className="flex flex-col">
                                                <span className="text-secondary tabular-nums">{dataHoraDeMovimento(m.criadoEm)}</span>
                                                <span className="text-xs text-quaternary">{m.atorNome ?? "Sistema"}</span>
                                            </div>
                                        </Table.Cell>
                                        <Table.Cell>
                                            <div className="flex flex-col">
                                                <span className="font-medium text-primary">{m.pecaNome}</span>
                                                <span className="text-xs text-quaternary">{m.pecaSku}</span>
                                            </div>
                                        </Table.Cell>
                                        <Table.Cell>
                                            <Badge type="pill-color" color={MOVIMENTO_TIPO_COLORS[m.tipo]} size="sm">
                                                {m.tipoRotulo}
                                            </Badge>
                                        </Table.Cell>
                                        <Table.Cell className="font-medium text-primary tabular-nums">
                                            {quantidadeComSinal(m.tipo, m.quantidade, m.unidade)}
                                        </Table.Cell>
                                        <Table.Cell className="text-secondary tabular-nums">
                                            {m.custoUnitario === null ? "—" : formatMoney(m.custoUnitario)}
                                        </Table.Cell>
                                        <Table.Cell className="text-secondary tabular-nums">
                                            {/* Gravado no movimento, não calculado aqui: é o que denuncia saldo torto. */}
                                            {quantidadeDePeca(m.saldoDepois, m.unidade)}
                                        </Table.Cell>
                                        <Table.Cell className="text-tertiary">
                                            <div className="flex flex-col">
                                                <span>{m.motivo ?? "—"}</span>
                                                {(m.osNumero || m.compraNumero) && (
                                                    <span className="text-xs text-quaternary">
                                                        {m.osNumero ? `OS #${m.osNumero}` : ""}
                                                        {m.osNumero && m.compraNumero ? " · " : ""}
                                                        {m.compraNumero ? `Compra #${m.compraNumero}` : ""}
                                                    </span>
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
        </section>
    );
}
