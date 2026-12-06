// Aba Fornecedores de /catalogo (TELAS §3.18; CAT-06). Mora no catálogo porque o orçamento precisa
// do fornecedor no item terceirizado mesmo com o módulo Estoque desligado; /estoque/fornecedores é
// só atalho para cá.
import { useMemo, useState } from "react";
import { Edit01, MessageCircle01 } from "@untitledui/icons";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { MobileList } from "@/components/application/table/mobile-list";
import { Table, TableCard } from "@/components/application/table/table";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Select } from "@/components/base/select/select";
import { FornecedorSheet } from "@/components/features/catalogo/fornecedor-sheet";
import { ListaShell } from "@/components/features/catalogo/lista-shell";
import { errorMessage } from "@/lib/api";
import { type CatalogoOpcoes, type Fornecedor, catalogoApi, catalogoKeys } from "@/lib/api/catalogo";
import { useAuth } from "@/lib/auth";
import { notify } from "@/lib/notify";
import { whatsAppLink } from "@/utils/phone";

const PAGE_SIZE = 20;

export function FornecedoresTab({ opcoes }: { opcoes: CatalogoOpcoes | undefined }) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();
    const [busca, setBusca] = useState("");
    const [situacao, setSituacao] = useState("ativos");
    const [page, setPage] = useState(1);
    const [editando, setEditando] = useState<Fornecedor | null>(null);
    const [abrirSheet, setAbrirSheet] = useState(false);

    // Fornecedor é cadastro do catálogo (não é peça): segue a permissão de editar serviços/kits.
    const podeEditar = opcoes?.podeEditarServicos ?? false;

    const params = useMemo(
        () => ({
            q: busca.trim() || undefined,
            ativo: situacao === "todos" ? undefined : situacao === "ativos",
            page,
            pageSize: PAGE_SIZE,
        }),
        [busca, situacao, page],
    );

    const { data, isLoading, isError, refetch } = useQuery({
        queryKey: catalogoKeys.fornecedores(tenant?.id, params),
        queryFn: () => catalogoApi.fornecedores.listar(params),
        enabled: !!tenant?.id,
    });

    const alternarAtivo = useMutation({
        mutationFn: ({ id, ativo }: { id: string; ativo: boolean }) => catalogoApi.fornecedores.ativo(id, ativo),
        onSuccess: (fornecedor) => {
            queryClient.invalidateQueries({ queryKey: catalogoKeys.todos(tenant?.id) });
            notify.success(fornecedor.ativo ? "Fornecedor ativado" : "Fornecedor desativado", fornecedor.nome);
        },
        onError: (erro) => notify.warning("Não deu para mudar a situação", errorMessage(erro)),
    });

    const fornecedores = data?.items ?? [];
    const temFiltro = busca.trim() !== "" || situacao !== "ativos";
    const totalPaginas = Math.max(1, Math.ceil((data?.total ?? 0) / PAGE_SIZE));

    const abrirNovo = podeEditar
        ? () => {
              setEditando(null);
              setAbrirSheet(true);
          }
        : undefined;

    const abrirEdicao = (fornecedor: Fornecedor) => {
        if (!podeEditar) return;
        setEditando(fornecedor);
        setAbrirSheet(true);
    };

    return (
        <>
            <ListaShell
                buscaLabel="Buscar fornecedor"
                buscaPlaceholder="Nome, contato ou CNPJ"
                busca={busca}
                onBusca={(v) => {
                    setBusca(v);
                    setPage(1);
                }}
                filtros={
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
                }
                criarLabel="Novo fornecedor"
                onCriar={abrirNovo}
                isLoading={isLoading}
                isError={isError}
                onTentarDeNovo={refetch}
                vazio={fornecedores.length === 0 && !temFiltro}
                vazioTitulo="Nenhum fornecedor cadastrado"
                vazioDescricao="Cadastre quem vende peças e quem faz serviço terceirizado (retífica, elétrica)."
                semResultado={fornecedores.length === 0 && temFiltro}
                onLimparFiltros={() => {
                    setBusca("");
                    setSituacao("ativos");
                    setPage(1);
                }}
                page={page}
                totalPaginas={totalPaginas}
                onPage={setPage}
            >
                <TableCard.Root>
                    <div className="hidden md:block">
                        <Table aria-label="Fornecedores">
                            <Table.Header>
                                <Table.Head id="nome" label="Fornecedor" isRowHeader className="w-full" />
                                <Table.Head id="contato" label="Contato" />
                                <Table.Head id="telefone" label="Telefone" />
                                <Table.Head id="prazo" label="Prazo" />
                                <Table.Head id="pecas" label="Peças" />
                                <Table.Head id="acoes" label="" />
                            </Table.Header>
                            <Table.Body items={fornecedores}>
                                {(fornecedor: Fornecedor) => (
                                    <Table.Row id={fornecedor.id}>
                                        <Table.Cell>
                                            <div className="flex items-center gap-2">
                                                <span className="font-medium text-primary">{fornecedor.nome}</span>
                                                {!fornecedor.ativo && (
                                                    <Badge size="sm" color="gray" type="pill-color">
                                                        Inativo
                                                    </Badge>
                                                )}
                                            </div>
                                            {fornecedor.documentoFormatado && <span className="text-xs text-tertiary">{fornecedor.documentoFormatado}</span>}
                                        </Table.Cell>
                                        <Table.Cell className="text-tertiary">{fornecedor.contato ?? "—"}</Table.Cell>
                                        <Table.Cell>
                                            {fornecedor.telefoneFormatado ? (
                                                <a
                                                    href={whatsAppLink(fornecedor.telefone) ?? undefined}
                                                    target="_blank"
                                                    rel="noreferrer"
                                                    className="inline-flex min-h-11 items-center gap-1.5 text-brand-secondary hover:text-brand-secondary_hover"
                                                >
                                                    <MessageCircle01 className="size-4" />
                                                    {fornecedor.telefoneFormatado}
                                                </a>
                                            ) : (
                                                <span className="text-tertiary">—</span>
                                            )}
                                        </Table.Cell>
                                        <Table.Cell className="text-tertiary tabular-nums">
                                            {fornecedor.prazoEntregaDias === null ? "—" : `${fornecedor.prazoEntregaDias} d`}
                                        </Table.Cell>
                                        <Table.Cell className="text-tertiary tabular-nums">{fornecedor.pecasVinculadas}</Table.Cell>
                                        <Table.Cell>
                                            {podeEditar && (
                                                <div className="flex justify-end gap-1">
                                                    <Button
                                                        color="tertiary"
                                                        size="sm"
                                                        iconLeading={Edit01}
                                                        onClick={() => abrirEdicao(fornecedor)}
                                                        className="min-h-11"
                                                    >
                                                        Editar
                                                    </Button>
                                                    <Button
                                                        color="link-gray"
                                                        size="sm"
                                                        onClick={() => alternarAtivo.mutate({ id: fornecedor.id, ativo: !fornecedor.ativo })}
                                                        className="min-h-11"
                                                    >
                                                        {fornecedor.ativo ? "Desativar" : "Ativar"}
                                                    </Button>
                                                </div>
                                            )}
                                        </Table.Cell>
                                    </Table.Row>
                                )}
                            </Table.Body>
                        </Table>
                    </div>

                    <MobileList
                        items={fornecedores}
                        getKey={(fornecedor) => fornecedor.id}
                        onOpen={podeEditar ? abrirEdicao : undefined}
                        getLabel={(fornecedor) => `Editar ${fornecedor.nome}`}
                    >
                        {(fornecedor) => (
                            <>
                                <div className="min-w-0">
                                    <p className="truncate font-medium text-primary">{fornecedor.nome}</p>
                                    <p className="text-xs text-tertiary">
                                        {fornecedor.contato ?? "Sem contato"}
                                        {fornecedor.telefoneFormatado ? ` · ${fornecedor.telefoneFormatado}` : ""}
                                    </p>
                                </div>
                                <div className="shrink-0 text-right text-xs text-tertiary">
                                    {fornecedor.prazoEntregaDias !== null && <p>{fornecedor.prazoEntregaDias} dias</p>}
                                    {!fornecedor.ativo && <p>Inativo</p>}
                                </div>
                            </>
                        )}
                    </MobileList>
                </TableCard.Root>
            </ListaShell>

            <FornecedorSheet open={abrirSheet} onClose={() => setAbrirSheet(false)} fornecedor={editando} />
        </>
    );
}
