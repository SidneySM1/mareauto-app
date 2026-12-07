// Aba Saldos de `/estoque` (TELAS §3.19; EST-01/EST-02). Abaixo do mínimo PRIMEIRO — a ordenação vem
// do servidor, e a tela reforça com cor: vermelho quando falta, amarelo quando está exatamente no
// mínimo (chegar no mínimo já é hora de comprar; esperar ficar abaixo é esperar o carro parar).
//
// O KPI "valor em estoque" fica aqui e não no cabeçalho da página porque é o número desta aba: é o
// dinheiro parado na prateleira, e quem olha saldo é quem decide sobre ele.
//
// Ações por linha seguem CONTEXTO §5.4: Movimentar e Histórico na linha; contagem individual e
// ficha da peça no menu. Não há ação destrutiva aqui — movimento de estoque não se apaga, se
// corrige com ajuste.
import { useMemo, useState } from "react";
import { useNavigate } from "react-router";
import { useQuery } from "@tanstack/react-query";
import { ClipboardCheck, Package, Plus, SearchLg, Tag01 } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { PaginationCardDefault } from "@/components/application/pagination/pagination";
import { MobileList } from "@/components/application/table/mobile-list";
import { Table, TableCard } from "@/components/application/table/table";
import { EmptyState, NoResults } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { type KpiItem, KpiStrip } from "@/components/shared/kpi-strip";
import { Can } from "@/components/shared/role-gate";
import { RowActions } from "@/components/shared/row-actions";
import { SkeletonList } from "@/components/shared/skeleton-list";
import type { SaldoItem, SaldosFiltro } from "@/lib/api/estoque";
import { estoqueApi, estoqueKeys } from "@/lib/api/estoque";
import { useAuth } from "@/lib/auth";
import { ESTOQUE_VAZIO, TOM_DO_SALDO_CLASSES, quantidadeDePeca, tomDoSaldo } from "@/lib/labels/estoque";
import { keepWithin } from "@/lib/query";
import { formatMoney } from "@/utils/money";

const TAMANHO_PAGINA = 20;

export interface SaldosTabProps {
    /** Abre a gaveta de movimento já com a peça escolhida. */
    onMovimentar: (peca: SaldoItem) => void;
    /** Abre a contagem de inventário (opcionalmente com uma peça pré-selecionada). */
    onInventariar: (peca?: SaldoItem) => void;
    /** Vem da URL (`?abaixoDoMinimo=true`), para o sino do `stock.below_minimum` cair já filtrado. */
    abaixoDoMinimo: boolean;
    onAbaixoDoMinimo: (valor: boolean) => void;
}

export function SaldosTab({ onMovimentar, onInventariar, abaixoDoMinimo, onAbaixoDoMinimo }: SaldosTabProps) {
    const { tenant } = useAuth();
    const navigate = useNavigate();
    const [busca, setBusca] = useState("");
    const [pagina, setPagina] = useState(1);

    const filtro = useMemo<SaldosFiltro>(
        () => ({ abaixoDoMinimo: abaixoDoMinimo || null, q: busca.trim() || undefined, page: pagina, pageSize: TAMANHO_PAGINA }),
        [abaixoDoMinimo, busca, pagina],
    );

    const lista = useQuery({
        queryKey: estoqueKeys.saldos(tenant?.id, filtro),
        queryFn: () => estoqueApi.saldos(filtro),
        placeholderData: keepWithin(tenant?.id ?? null),
    });

    const itens = lista.data?.items ?? [];
    const resumo = lista.data?.resumo;
    const total = lista.data?.total ?? 0;
    const totalPaginas = Math.max(1, Math.ceil(total / TAMANHO_PAGINA));

    const kpis: KpiItem[] = [
        { key: "pecas", label: "Peças no catálogo", value: resumo?.pecas ?? 0, hint: "Ativas", icon: Tag01 },
        {
            key: "falta",
            label: "Abaixo do mínimo",
            value: resumo?.abaixoDoMinimo ?? 0,
            hint: resumo?.abaixoDoMinimo ? "Precisa comprar" : "Nada faltando",
            icon: Package,
            tone: resumo?.abaixoDoMinimo ? "error" : "success",
            onClick: () => onAbaixoDoMinimo(true),
        },
        {
            key: "valor",
            label: "Valor em estoque",
            value: formatMoney(resumo?.valorEmEstoque ?? 0),
            hint: "Saldo × custo médio",
            icon: Tag01,
        },
        {
            key: "reservado",
            label: "Reservado",
            value: quantidadeDePeca(resumo?.reservado ?? 0),
            hint: "Comprometido com OS aberta",
            icon: ClipboardCheck,
        },
    ];

    function trocarFiltro(fn: () => void) {
        fn();
        setPagina(1);
    }

    return (
        <section className="flex flex-col gap-4">
            <KpiStrip items={kpis} isLoading={lista.isPending} columns={4} />

            {/* `linha-de-filtros` impõe 44 px a todo controle da linha (CONTEXTO §5.4): nada de min-h-11 aqui. */}
            <div className="linha-de-filtros flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
                <Input
                    aria-label="Buscar peça por nome, código ou aplicação"
                    icon={SearchLg}
                    size="md"
                    type="search"
                    placeholder="Buscar peça"
                    value={busca}
                    onChange={(v) => trocarFiltro(() => setBusca(v))}
                    className="w-full sm:w-80"
                />
                <div className="flex flex-wrap items-center gap-2">
                    <Button
                        size="md"
                        color={abaixoDoMinimo ? "primary" : "secondary"}
                        onClick={() => trocarFiltro(() => onAbaixoDoMinimo(!abaixoDoMinimo))}
                    >
                        {abaixoDoMinimo ? "Mostrando só o que falta" : "Só abaixo do mínimo"}
                    </Button>
                    <Can permission="estoque.movimentar">
                        <Button size="md" color="secondary" iconLeading={ClipboardCheck} onClick={() => onInventariar()}>
                            Inventário
                        </Button>
                    </Can>
                </div>
            </div>

            {lista.isError ? (
                <ErrorState error={lista.error} onRetry={() => lista.refetch()} isRetrying={lista.isFetching} />
            ) : lista.isPending ? (
                <SkeletonList count={5} variant="row" />
            ) : itens.length === 0 ? (
                busca.trim() || abaixoDoMinimo ? (
                    <NoResults
                        onClear={() =>
                            trocarFiltro(() => {
                                setBusca("");
                                onAbaixoDoMinimo(false);
                            })
                        }
                        description="Nenhuma peça com estes filtros."
                    />
                ) : (
                    <EmptyState
                        icon={Package}
                        title={ESTOQUE_VAZIO.saldos.title}
                        description={ESTOQUE_VAZIO.saldos.description}
                        action={{ label: "Abrir o catálogo de peças", href: "/catalogo?aba=pecas" }}
                    />
                )
            ) : (
                <TableCard.Root>
                    <MobileList items={itens} getKey={(p) => p.pecaId}>
                        {(peca) => (
                            <div className="flex w-full flex-col gap-2">
                                <div className="flex items-start justify-between gap-3">
                                    <div className="flex min-w-0 flex-col">
                                        <span className="font-medium text-primary">{peca.nome}</span>
                                        <span className="text-xs text-quaternary">
                                            {peca.sku}
                                            {peca.localizacao ? ` · ${peca.localizacao}` : ""}
                                        </span>
                                    </div>
                                    <div className="flex shrink-0 flex-col items-end">
                                        <span className={cxSaldo(peca)}>{quantidadeDePeca(peca.disponivel, peca.unidade)}</span>
                                        <span className="text-xs text-quaternary">
                                            {peca.minimo ? `mínimo ${quantidadeDePeca(peca.minimo)}` : "sem mínimo"}
                                        </span>
                                    </div>
                                </div>
                                {peca.abaixoDoMinimo && (
                                    <Badge type="pill-color" color="error" size="sm" className="self-start">
                                        Comprar {quantidadeDePeca(peca.aComprar, peca.unidade)}
                                    </Badge>
                                )}
                                <div className="flex justify-end">{acoes(peca)}</div>
                            </div>
                        )}
                    </MobileList>

                    <div className="hidden md:block">
                        <Table aria-label="Saldos de peças">
                            <Table.Header>
                                <Table.Head id="peca" label="Peça" isRowHeader className="w-full" />
                                <Table.Head id="local" label="Local" />
                                <Table.Head id="saldo" label="Saldo" />
                                <Table.Head id="reservado" label="Reservado" />
                                <Table.Head id="disponivel" label="Disponível" />
                                <Table.Head id="minimo" label="Mínimo" />
                                <Table.Head id="custo" label="Custo médio" />
                                <Table.Head id="acoes" label="" />
                            </Table.Header>
                            <Table.Body items={itens}>
                                {(peca: SaldoItem) => (
                                    <Table.Row id={peca.pecaId}>
                                        <Table.Cell>
                                            <div className="flex flex-col">
                                                <span className="font-medium text-primary">{peca.nome}</span>
                                                <span className="text-xs text-quaternary">
                                                    {peca.sku}
                                                    {peca.fornecedorPreferido ? ` · ${peca.fornecedorPreferido}` : ""}
                                                </span>
                                            </div>
                                        </Table.Cell>
                                        <Table.Cell className="text-tertiary">{peca.localizacao ?? "—"}</Table.Cell>
                                        <Table.Cell className="text-secondary tabular-nums">
                                            {quantidadeDePeca(peca.saldo, peca.unidade)}
                                        </Table.Cell>
                                        <Table.Cell className="text-tertiary tabular-nums">
                                            {peca.reservado > 0 ? quantidadeDePeca(peca.reservado) : "—"}
                                        </Table.Cell>
                                        <Table.Cell>
                                            <div className="flex flex-col">
                                                <span className={cxSaldo(peca)}>{quantidadeDePeca(peca.disponivel)}</span>
                                                {peca.abaixoDoMinimo && (
                                                    <span className="text-xs text-error-primary">
                                                        comprar {quantidadeDePeca(peca.aComprar)}
                                                    </span>
                                                )}
                                            </div>
                                        </Table.Cell>
                                        <Table.Cell className="text-tertiary tabular-nums">
                                            {peca.minimo ? quantidadeDePeca(peca.minimo) : "—"}
                                        </Table.Cell>
                                        <Table.Cell className="text-secondary tabular-nums">
                                            {/* Custo médio só aparece para quem tem `catalogo.ver_custo_peca`;
                                                sem permissão o backend não manda e aqui fica o traço. */}
                                            {peca.custoMedio === null ? "—" : formatMoney(peca.custoMedio)}
                                        </Table.Cell>
                                        <Table.Cell>{acoes(peca)}</Table.Cell>
                                    </Table.Row>
                                )}
                            </Table.Body>
                        </Table>
                    </div>

                    {totalPaginas > 1 && (
                        <PaginationCardDefault page={pagina} total={totalPaginas} onPageChange={setPagina} />
                    )}
                </TableCard.Root>
            )}
        </section>
    );

    function acoes(peca: SaldoItem) {
        return (
            <RowActions
                menuLabel={`Mais ações da peça ${peca.nome}`}
                acoes={[
                    { chave: "movimentar", rotulo: "Movimentar", icone: Plus, onAction: () => onMovimentar(peca) },
                    {
                        chave: "historico",
                        rotulo: "Histórico",
                        onAction: () => navigate(`/estoque?aba=movimentos&pecaId=${peca.pecaId}`),
                    },
                    { chave: "contar", rotulo: "Contar esta peça", icone: ClipboardCheck, soNoMenu: true, onAction: () => onInventariar(peca) },
                    { chave: "catalogo", rotulo: "Abrir no catálogo", soNoMenu: true, href: "/catalogo?aba=pecas" },
                ]}
            />
        );
    }
}

/** Classe do número de disponível, pelo tom do saldo (tokens semânticos, nunca cor literal). */
function cxSaldo(peca: SaldoItem) {
    return `tabular-nums ${TOM_DO_SALDO_CLASSES[tomDoSaldo(peca.disponivel, peca.minimo)]}`;
}
