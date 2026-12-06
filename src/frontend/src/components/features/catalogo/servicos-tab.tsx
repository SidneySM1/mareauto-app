// Aba Serviços de /catalogo (TELAS §3.18): tabela no desktop, cards no celular, criar/editar em
// sheet. Ações da aba: "Restaurar catálogo padrão" (só adiciona o que falta) e "Reajuste em lote".
import { useMemo, useState } from "react";
import { Edit01, RefreshCcw01, TrendUp02 } from "@untitledui/icons";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { MobileList } from "@/components/application/table/mobile-list";
import { Table, TableCard } from "@/components/application/table/table";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Select } from "@/components/base/select/select";
import { ListaShell } from "@/components/features/catalogo/lista-shell";
import { ReajusteModal } from "@/components/features/catalogo/reajuste-modal";
import { ServicoSheet } from "@/components/features/catalogo/servico-sheet";
import { errorMessage } from "@/lib/api";
import { type CatalogoOpcoes, type Servico, catalogoApi, catalogoKeys } from "@/lib/api/catalogo";
import { useAuth } from "@/lib/auth";
import { PRICE_TYPE_LABELS, garantiaLabel, tempoLabel } from "@/lib/labels/catalogo";
import { notify } from "@/lib/notify";
import { formatMoney } from "@/utils/money";

const PAGE_SIZE = 20;

export function ServicosTab({ opcoes }: { opcoes: CatalogoOpcoes | undefined }) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();
    const [busca, setBusca] = useState("");
    const [categoria, setCategoria] = useState("todas");
    const [situacao, setSituacao] = useState("ativos");
    const [page, setPage] = useState(1);
    const [editando, setEditando] = useState<Servico | null>(null);
    const [abrirSheet, setAbrirSheet] = useState(false);
    const [abrirReajuste, setAbrirReajuste] = useState(false);

    const podeEditar = opcoes?.podeEditarServicos ?? false;

    const params = useMemo(
        () => ({
            q: busca.trim() || undefined,
            categoria: categoria === "todas" ? undefined : categoria,
            ativo: situacao === "todos" ? undefined : situacao === "ativos",
            page,
            pageSize: PAGE_SIZE,
        }),
        [busca, categoria, situacao, page],
    );

    const { data, isLoading, isError, refetch } = useQuery({
        queryKey: catalogoKeys.servicos(tenant?.id, params),
        queryFn: () => catalogoApi.servicos.listar(params),
        enabled: !!tenant?.id,
    });

    const alternarAtivo = useMutation({
        mutationFn: ({ id, ativo }: { id: string; ativo: boolean }) => catalogoApi.servicos.ativo(id, ativo),
        onSuccess: (servico) => {
            queryClient.invalidateQueries({ queryKey: catalogoKeys.todos(tenant?.id) });
            notify.success(servico.ativo ? "Serviço ativado" : "Serviço desativado", servico.nome);
        },
        onError: (erro) => notify.warning("Não deu para mudar a situação", errorMessage(erro)),
    });

    const restaurar = useMutation({
        mutationFn: () => catalogoApi.restaurarPadrao(),
        onSuccess: (r) => {
            queryClient.invalidateQueries({ queryKey: catalogoKeys.todos(tenant?.id) });
            notify.success(
                r.servicosCriados + r.kitsCriados === 0 ? "Catálogo já está completo" : `${r.servicosCriados} serviços e ${r.kitsCriados} kits adicionados`,
                "Nada que você já ajustou foi alterado.",
            );
        },
        onError: (erro) => notify.warning("Não deu para restaurar o padrão", errorMessage(erro)),
    });

    const servicos = data?.items ?? [];
    const temFiltro = busca.trim() !== "" || categoria !== "todas" || situacao !== "ativos";
    const totalPaginas = Math.max(1, Math.ceil((data?.total ?? 0) / PAGE_SIZE));

    const abrirNovo = podeEditar
        ? () => {
              setEditando(null);
              setAbrirSheet(true);
          }
        : undefined;

    const abrirEdicao = (servico: Servico) => {
        if (!podeEditar) return;
        setEditando(servico);
        setAbrirSheet(true);
    };

    return (
        <>
            <ListaShell
                buscaLabel="Buscar serviço"
                buscaPlaceholder="Nome, código ou outro nome"
                busca={busca}
                onBusca={(v) => {
                    setBusca(v);
                    setPage(1);
                }}
                filtros={
                    <>
                        <Select
                            label="Categoria"
                            hideLabel
                            size="sm"
                            className="w-40"
                            value={categoria}
                            onChange={(v) => {
                                setCategoria(v);
                                setPage(1);
                            }}
                            options={[{ id: "todas", label: "Todas as categorias" }, ...(opcoes?.categorias ?? []).map((c) => ({ id: c, label: c }))]}
                        />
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
                                { id: "ativos", label: "Ativos" },
                                { id: "inativos", label: "Inativos" },
                                { id: "todos", label: "Todos" },
                            ]}
                        />
                    </>
                }
                acoes={
                    <>
                        {podeEditar && (
                            <Button
                                color="secondary"
                                size="md"
                                iconLeading={RefreshCcw01}
                                onClick={() => restaurar.mutate()}
                                isLoading={restaurar.isPending}
                                className="min-h-11"
                            >
                                Restaurar padrão
                            </Button>
                        )}
                        {opcoes?.podeReajustar && (
                            <Button color="secondary" size="md" iconLeading={TrendUp02} onClick={() => setAbrirReajuste(true)} className="min-h-11">
                                Reajuste
                            </Button>
                        )}
                    </>
                }
                criarLabel="Novo serviço"
                onCriar={abrirNovo}
                isLoading={isLoading}
                isError={isError}
                onTentarDeNovo={refetch}
                vazio={servicos.length === 0 && !temFiltro}
                vazioTitulo="Nenhum serviço no catálogo"
                vazioDescricao="Cadastre os serviços da oficina ou restaure o catálogo padrão com ~40 serviços comuns."
                semResultado={servicos.length === 0 && temFiltro}
                onLimparFiltros={() => {
                    setBusca("");
                    setCategoria("todas");
                    setSituacao("ativos");
                    setPage(1);
                }}
                page={page}
                totalPaginas={totalPaginas}
                onPage={setPage}
            >
                <TableCard.Root>
                    {/* Desktop */}
                    <div className="hidden md:block">
                        <Table aria-label="Serviços do catálogo">
                            <Table.Header>
                                <Table.Head id="nome" label="Serviço" isRowHeader className="w-full" />
                                <Table.Head id="categoria" label="Categoria" />
                                <Table.Head id="tempo" label="Tempo" />
                                <Table.Head id="preco" label="Preço" />
                                <Table.Head id="garantia" label="Garantia" />
                                <Table.Head id="acoes" label="" />
                            </Table.Header>
                            <Table.Body items={servicos}>
                                {(servico: Servico) => (
                                    <Table.Row id={servico.id}>
                                        <Table.Cell>
                                            <div className="flex items-center gap-2">
                                                <span className="font-medium text-primary">{servico.nome}</span>
                                                {!servico.ativo && (
                                                    <Badge size="sm" color="gray" type="pill-color">
                                                        Inativo
                                                    </Badge>
                                                )}
                                            </div>
                                            <span className="font-mono text-xs text-tertiary">{servico.codigo}</span>
                                        </Table.Cell>
                                        <Table.Cell className="text-tertiary">{servico.categoria}</Table.Cell>
                                        <Table.Cell className="text-tertiary tabular-nums">{tempoLabel(servico.minutosPadrao)}</Table.Cell>
                                        <Table.Cell>
                                            <span className="font-medium text-primary tabular-nums">{formatMoney(servico.preco)}</span>
                                            {servico.tipoPreco === "Hourly" && (
                                                <span className="block text-xs text-tertiary">
                                                    {PRICE_TYPE_LABELS.Hourly} · {formatMoney(servico.valorHoraEfetivo)}/h
                                                </span>
                                            )}
                                        </Table.Cell>
                                        <Table.Cell className="text-tertiary">{garantiaLabel(servico.garantiaDias, servico.garantiaKm)}</Table.Cell>
                                        <Table.Cell>
                                            {podeEditar && (
                                                <div className="flex justify-end gap-1">
                                                    <Button
                                                        color="tertiary"
                                                        size="sm"
                                                        iconLeading={Edit01}
                                                        onClick={() => abrirEdicao(servico)}
                                                        className="min-h-11"
                                                    >
                                                        Editar
                                                    </Button>
                                                    <Button
                                                        color="link-gray"
                                                        size="sm"
                                                        onClick={() => alternarAtivo.mutate({ id: servico.id, ativo: !servico.ativo })}
                                                        className="min-h-11"
                                                    >
                                                        {servico.ativo ? "Desativar" : "Ativar"}
                                                    </Button>
                                                </div>
                                            )}
                                        </Table.Cell>
                                    </Table.Row>
                                )}
                            </Table.Body>
                        </Table>
                    </div>

                    {/* Celular */}
                    <MobileList
                        items={servicos}
                        getKey={(servico) => servico.id}
                        onOpen={podeEditar ? abrirEdicao : undefined}
                        getLabel={(servico) => `Editar ${servico.nome}`}
                    >
                        {(servico) => (
                            <>
                                <div className="min-w-0">
                                    <p className="truncate font-medium text-primary">{servico.nome}</p>
                                    <p className="text-xs text-tertiary">
                                        <span className="font-mono">{servico.codigo}</span> · {servico.categoria} · {tempoLabel(servico.minutosPadrao)}
                                    </p>
                                </div>
                                <div className="shrink-0 text-right">
                                    <p className="font-semibold text-primary tabular-nums">{formatMoney(servico.preco)}</p>
                                    {!servico.ativo && <span className="text-xs text-tertiary">Inativo</span>}
                                </div>
                            </>
                        )}
                    </MobileList>
                </TableCard.Root>
            </ListaShell>

            <ServicoSheet
                open={abrirSheet}
                onClose={() => setAbrirSheet(false)}
                servico={editando}
                categorias={opcoes?.categorias ?? ["Geral"]}
                valorHoraPadrao={opcoes?.valorHoraPadrao ?? 120}
            />
            <ReajusteModal
                open={abrirReajuste}
                onClose={() => setAbrirReajuste(false)}
                alvoInicial="servicos"
                categorias={opcoes?.categorias ?? []}
            />
        </>
    );
}
