// Aba Peças de /catalogo (TELAS §3.18; CAT-02): custo e markup só para quem tem
// `catalogo.ver_custo_peca`; colunas de saldo só com o módulo Estoque ligado (quem mantém o saldo é
// o Estoque — aqui é só leitura).
import { useMemo, useState } from "react";
import { Edit01, TrendUp02 } from "@untitledui/icons";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { MobileList } from "@/components/application/table/mobile-list";
import { Table, TableCard } from "@/components/application/table/table";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Select } from "@/components/base/select/select";
import { ListaShell } from "@/components/features/catalogo/lista-shell";
import { PecaSheet } from "@/components/features/catalogo/peca-sheet";
import { ReajusteModal } from "@/components/features/catalogo/reajuste-modal";
import { errorMessage } from "@/lib/api";
import { type CatalogoOpcoes, type Peca, catalogoApi, catalogoKeys } from "@/lib/api/catalogo";
import { useAuth } from "@/lib/auth";
import { garantiaLabel } from "@/lib/labels/catalogo";
import { notify } from "@/lib/notify";
import { formatMoney, formatPercent } from "@/utils/money";

const PAGE_SIZE = 20;

export function PecasTab({ opcoes }: { opcoes: CatalogoOpcoes | undefined }) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();
    const [busca, setBusca] = useState("");
    const [fabricante, setFabricante] = useState("todos");
    const [situacao, setSituacao] = useState("ativos");
    const [page, setPage] = useState(1);
    const [editando, setEditando] = useState<Peca | null>(null);
    const [abrirSheet, setAbrirSheet] = useState(false);
    const [abrirReajuste, setAbrirReajuste] = useState(false);

    const podeEditar = opcoes?.podeEditarPecas ?? false;
    const verCusto = opcoes?.podeVerCusto ?? false;
    const estoqueLigado = opcoes?.estoqueLigado ?? false;

    const params = useMemo(
        () => ({
            q: busca.trim() || undefined,
            fabricante: fabricante === "todos" ? undefined : fabricante,
            ativo: situacao === "todos" ? undefined : situacao === "ativos",
            page,
            pageSize: PAGE_SIZE,
        }),
        [busca, fabricante, situacao, page],
    );

    const { data, isLoading, isError, refetch } = useQuery({
        queryKey: catalogoKeys.pecas(tenant?.id, params),
        queryFn: () => catalogoApi.pecas.listar(params),
        enabled: !!tenant?.id,
    });

    const alternarAtivo = useMutation({
        mutationFn: ({ id, ativo }: { id: string; ativo: boolean }) => catalogoApi.pecas.ativo(id, ativo),
        onSuccess: (peca) => {
            queryClient.invalidateQueries({ queryKey: catalogoKeys.todos(tenant?.id) });
            notify.success(peca.ativo ? "Peça ativada" : "Peça desativada", peca.nome);
        },
        onError: (erro) => notify.warning("Não deu para mudar a situação", errorMessage(erro)),
    });

    const pecas = data?.items ?? [];
    const temFiltro = busca.trim() !== "" || fabricante !== "todos" || situacao !== "ativos";
    const totalPaginas = Math.max(1, Math.ceil((data?.total ?? 0) / PAGE_SIZE));

    const abrirNovo = podeEditar
        ? () => {
              setEditando(null);
              setAbrirSheet(true);
          }
        : undefined;

    const abrirEdicao = (peca: Peca) => {
        if (!podeEditar) return;
        setEditando(peca);
        setAbrirSheet(true);
    };

    return (
        <>
            <ListaShell
                buscaLabel="Buscar peça"
                buscaPlaceholder="Nome, SKU, fabricante ou aplicação"
                busca={busca}
                onBusca={(v) => {
                    setBusca(v);
                    setPage(1);
                }}
                filtros={
                    <>
                        {(opcoes?.fabricantes.length ?? 0) > 0 && (
                            <Select
                                label="Fabricante"
                                hideLabel
                                size="sm"
                                className="w-40"
                                value={fabricante}
                                onChange={(v) => {
                                    setFabricante(v);
                                    setPage(1);
                                }}
                                options={[{ id: "todos", label: "Todos os fabricantes" }, ...(opcoes?.fabricantes ?? []).map((f) => ({ id: f, label: f }))]}
                            />
                        )}
                        <Select
                            label="Situação"
                            hideLabel
                            size="sm"
                            className="w-36"
                            value={situacao}
                            onChange={(v) => {
                                setSituacao(v);
                                setPage(1);
                            }}
                            options={[
                                { id: "ativos", label: "Ativas" },
                                { id: "inativos", label: "Inativas" },
                                { id: "todos", label: "Todas" },
                            ]}
                        />
                    </>
                }
                acoes={
                    opcoes?.podeReajustar ? (
                        <Button color="secondary" size="md" iconLeading={TrendUp02} onClick={() => setAbrirReajuste(true)} className="min-h-11">
                            Reajuste
                        </Button>
                    ) : undefined
                }
                criarLabel="Nova peça"
                onCriar={abrirNovo}
                isLoading={isLoading}
                isError={isError}
                onTentarDeNovo={refetch}
                vazio={pecas.length === 0 && !temFiltro}
                vazioTitulo="Nenhuma peça no catálogo"
                vazioDescricao="Cadastre as peças que a oficina mais usa para o orçamento achá-las pelo nome ou pelo código."
                semResultado={pecas.length === 0 && temFiltro}
                onLimparFiltros={() => {
                    setBusca("");
                    setFabricante("todos");
                    setSituacao("ativos");
                    setPage(1);
                }}
                page={page}
                totalPaginas={totalPaginas}
                onPage={setPage}
            >
                <TableCard.Root>
                    <div className="hidden md:block">
                        <Table aria-label="Peças do catálogo">
                            <Table.Header>
                                <Table.Head id="nome" label="Peça" isRowHeader className="w-full" />
                                <Table.Head id="fabricante" label="Fabricante" />
                                {verCusto && <Table.Head id="custo" label="Custo" />}
                                {verCusto && <Table.Head id="markup" label="Markup" />}
                                <Table.Head id="preco" label="Venda" />
                                {estoqueLigado && <Table.Head id="saldo" label="Saldo" />}
                                <Table.Head id="acoes" label="" />
                            </Table.Header>
                            <Table.Body items={pecas}>
                                {(peca: Peca) => (
                                    <Table.Row id={peca.id}>
                                        <Table.Cell>
                                            <div className="flex items-center gap-2">
                                                <span className="font-medium text-primary">{peca.nome}</span>
                                                {!peca.ativo && (
                                                    <Badge size="sm" color="gray" type="pill-color">
                                                        Inativa
                                                    </Badge>
                                                )}
                                            </div>
                                            <span className="font-mono text-xs text-tertiary">{peca.sku}</span>
                                            {peca.aplicacao && <span className="block text-xs text-tertiary">{peca.aplicacao}</span>}
                                        </Table.Cell>
                                        <Table.Cell className="text-tertiary">{peca.fabricante ?? "—"}</Table.Cell>
                                        {verCusto && <Table.Cell className="text-tertiary tabular-nums">{formatMoney(peca.custo)}</Table.Cell>}
                                        {verCusto && (
                                            <Table.Cell className="text-tertiary tabular-nums">{formatPercent(peca.markupPercent)}</Table.Cell>
                                        )}
                                        <Table.Cell>
                                            <span className="font-medium text-primary tabular-nums">{formatMoney(peca.precoVenda)}</span>
                                            <span className="block text-xs text-tertiary">
                                                por {peca.unidade} · {garantiaLabel(peca.garantiaDias, null)}
                                            </span>
                                        </Table.Cell>
                                        {estoqueLigado && (
                                            <Table.Cell>
                                                <span className="tabular-nums text-primary">{peca.saldoDisponivel ?? 0}</span>
                                                {peca.estoqueMinimo !== null && (peca.saldo ?? 0) <= peca.estoqueMinimo && (
                                                    <Badge size="sm" color="warning" type="pill-color">
                                                        Abaixo do mínimo
                                                    </Badge>
                                                )}
                                            </Table.Cell>
                                        )}
                                        <Table.Cell>
                                            {podeEditar && (
                                                <div className="flex justify-end gap-1">
                                                    <Button color="tertiary" size="sm" iconLeading={Edit01} onClick={() => abrirEdicao(peca)} className="min-h-11">
                                                        Editar
                                                    </Button>
                                                    <Button
                                                        color="link-gray"
                                                        size="sm"
                                                        onClick={() => alternarAtivo.mutate({ id: peca.id, ativo: !peca.ativo })}
                                                        className="min-h-11"
                                                    >
                                                        {peca.ativo ? "Desativar" : "Ativar"}
                                                    </Button>
                                                </div>
                                            )}
                                        </Table.Cell>
                                    </Table.Row>
                                )}
                            </Table.Body>
                        </Table>
                    </div>

                    <MobileList items={pecas} getKey={(peca) => peca.id} onOpen={podeEditar ? abrirEdicao : undefined} getLabel={(peca) => `Editar ${peca.nome}`}>
                        {(peca) => (
                            <>
                                <div className="min-w-0">
                                    <p className="truncate font-medium text-primary">{peca.nome}</p>
                                    <p className="text-xs text-tertiary">
                                        <span className="font-mono">{peca.sku}</span>
                                        {peca.fabricante ? ` · ${peca.fabricante}` : ""}
                                    </p>
                                </div>
                                <div className="shrink-0 text-right">
                                    <p className="font-semibold text-primary tabular-nums">{formatMoney(peca.precoVenda)}</p>
                                    {estoqueLigado && <p className="text-xs text-tertiary">{peca.saldoDisponivel ?? 0} em estoque</p>}
                                    {!peca.ativo && <span className="text-xs text-tertiary">Inativa</span>}
                                </div>
                            </>
                        )}
                    </MobileList>
                </TableCard.Root>
            </ListaShell>

            <PecaSheet
                open={abrirSheet}
                onClose={() => setAbrirSheet(false)}
                peca={editando}
                unidades={opcoes?.unidades ?? ["UN"]}
                podeVerCusto={verCusto}
                estoqueLigado={estoqueLigado}
            />
            <ReajusteModal open={abrirReajuste} onClose={() => setAbrirReajuste(false)} alvoInicial="pecas" categorias={opcoes?.fabricantes ?? []} />
        </>
    );
}
