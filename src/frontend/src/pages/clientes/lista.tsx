// /clientes · Clientes (TELAS §3.13): busca unificada (nome, telefone, documento, e-mail), filtros de
// tipo e de "sem visita desde", tabela no desktop e cards no celular, "+ Cliente" numa folha mínima.
// Estado vazio oferece o cadastro e a importação (que nasce "em breve").
import { useMemo, useState } from "react";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { MessageChatCircle, Plus, SearchLg, Upload01, Users01 } from "@untitledui/icons";
import { useNavigate } from "react-router";
import { PaginationCardDefault } from "@/components/application/pagination/pagination";
import { MobileList } from "@/components/application/table/mobile-list";
import { Table, TableCard } from "@/components/application/table/table";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { CustomerCard } from "@/components/features/clientes/customer-card";
import { CustomerFormSheet } from "@/components/features/clientes/customer-form-sheet";
import { ImportWizard } from "@/components/features/clientes/import-wizard";
import { SelosDoCliente } from "@/components/features/niveis/selo-de-nivel";
import { CustomerAvatar } from "@/components/shared/customer-avatar";
import { EmptyState, NoResults } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { FilterBar } from "@/components/shared/filter-bar";
import { Can } from "@/components/shared/role-gate";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { type ClienteLista, type ClientesFiltro, clientesApi, clientesKeys } from "@/lib/api/clientes";
import type { CustomerType } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { CUSTOMER_TYPE_SHORT_LABELS } from "@/lib/labels/clientes";
import { useSettings } from "@/lib/settings";
import { formatPhone } from "@/utils/phone";

type TipoFiltro = "todos" | CustomerType | "sem-visita";

const FILTROS: { id: TipoFiltro; label: string }[] = [
    { id: "todos", label: "Todos" },
    { id: "Individual", label: "Pessoa física" },
    { id: "Company", label: "Empresa" },
    { id: "sem-visita", label: "Sem visita há 6 meses" },
];

/** ISO date de 6 meses atrás — o corte do chip "sem visita". */
function seisMesesAtras() {
    const d = new Date();
    d.setMonth(d.getMonth() - 6);
    return d.toISOString().slice(0, 10);
}

function formatarData(iso: string | null) {
    return iso ? new Date(iso).toLocaleDateString("pt-BR", { day: "2-digit", month: "2-digit", year: "numeric" }) : "—";
}

export default function ClientesListaPage() {
    const navigate = useNavigate();
    const { tenant } = useAuth();
    const { isModuleEnabled } = useSettings();
    const [busca, setBusca] = useState("");
    const [filtro, setFiltro] = useState<TipoFiltro>("todos");
    const [page, setPage] = useState(1);
    const [novoAberto, setNovoAberto] = useState(false);
    const [importarAberto, setImportarAberto] = useState(false);

    const financeiro = isModuleEnabled("financeiro");

    const params = useMemo<ClientesFiltro>(
        () => ({
            page,
            pageSize: 20,
            q: busca.trim() || undefined,
            tipo: filtro === "Individual" || filtro === "Company" ? filtro : undefined,
            semVisitaDesde: filtro === "sem-visita" ? seisMesesAtras() : undefined,
            sort: "nome",
        }),
        [page, busca, filtro],
    );

    const consulta = useQuery({
        queryKey: clientesKeys.lista(tenant?.id, params),
        queryFn: () => clientesApi.listar(params),
        // Trocar página/filtro mantém a lista anterior na tela até a nova chegar.
        placeholderData: keepPreviousData,
    });

    const itens = consulta.data?.items ?? [];
    const total = consulta.data?.total ?? 0;
    const temFiltro = !!params.q || filtro !== "todos";
    const totalPaginas = Math.ceil(total / (params.pageSize ?? 20));

    function abrirFicha(cliente: ClienteLista) {
        navigate(`/clientes/${cliente.id}`);
    }

    function limparFiltros() {
        setBusca("");
        setFiltro("todos");
        setPage(1);
    }

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-col gap-4 sm:flex-row sm:items-start sm:justify-between">
                <div className="flex flex-col gap-1">
                    <h1 className="text-display-xs font-semibold text-primary">Clientes</h1>
                    <p className="text-md text-tertiary">
                        {total > 0 ? `${total} ${total === 1 ? "cliente cadastrado" : "clientes cadastrados"}` : "Quem já passou pela oficina."}
                    </p>
                </div>
                <Can permission="clientes.editar">
                    <Button size="lg" iconLeading={Plus} className="min-h-11" onClick={() => setNovoAberto(true)}>
                        Cliente
                    </Button>
                </Can>
            </header>

            <FilterBar
                aria-label="Filtrar clientes"
                options={FILTROS}
                value={filtro}
                onChange={(id) => {
                    setFiltro(id as TipoFiltro);
                    setPage(1);
                }}
            >
                <Input
                    aria-label="Buscar cliente"
                    icon={SearchLg}
                    size="md"
                    type="search"
                    placeholder="Nome, telefone, CPF/CNPJ ou e-mail"
                    value={busca}
                    onChange={(v) => {
                        setBusca(v);
                        setPage(1);
                    }}
                    className="w-full sm:w-80"
                />
            </FilterBar>

            {consulta.isError ? (
                <ErrorState error={consulta.error} onRetry={() => consulta.refetch()} isRetrying={consulta.isFetching} />
            ) : consulta.isLoading ? (
                <SkeletonList count={5} variant="row" />
            ) : itens.length === 0 ? (
                temFiltro ? (
                    <NoResults onClear={limparFiltros} description="Tente outro nome, telefone ou documento." />
                ) : (
                    <EmptyState
                        icon={Users01}
                        title="Nenhum cliente cadastrado ainda"
                        description="Cadastre com nome e telefone — o resto pode vir depois, no check-in."
                        action={{ label: "Cadastrar cliente", onClick: () => setNovoAberto(true), icon: Plus }}
                        secondary={{ label: "Importar planilha", onClick: () => setImportarAberto(true), icon: Upload01 }}
                    />
                )
            ) : (
                <TableCard.Root>
                    {/* Celular: cards com Ligar/WhatsApp. Desktop: tabela. */}
                    <MobileList items={itens} getKey={(c) => c.id} onOpen={abrirFicha} getLabel={(c) => `Abrir ficha de ${c.nome}`}>
                        {(cliente) => <CustomerCard cliente={cliente} className="w-full ring-0" hideActions />}
                    </MobileList>

                    <div className="hidden md:block">
                        <Table aria-label="Clientes" onRowAction={(key) => navigate(`/clientes/${key}`)}>
                            <Table.Header>
                                <Table.Head id="nome" label="Cliente" isRowHeader className="w-full" />
                                <Table.Head id="telefone" label="Telefone" />
                                <Table.Head id="tipo" label="Tipo" />
                                <Table.Head id="cidade" label="Cidade" />
                                <Table.Head id="visita" label="Última visita" />
                                {financeiro && <Table.Head id="saldo" label="Saldo" />}
                            </Table.Header>
                            <Table.Body items={itens}>
                                {(cliente: ClienteLista) => (
                                    <Table.Row id={cliente.id} className="cursor-pointer">
                                        <Table.Cell>
                                            <div className="flex items-center gap-3">
                                                <CustomerAvatar nome={cliente.nome} tipo={cliente.tipo} className="shrink-0" />
                                                <div className="flex min-w-0 flex-col">
                                                    <span className="flex min-w-0 flex-wrap items-center gap-2">
                                                        <span className="min-w-0 truncate font-medium text-primary">
                                                            {cliente.nomeFantasia || cliente.nome}
                                                        </span>
                                                        {/* Selo de nível embutido na linha (API §25) — nenhuma chamada por linha. */}
                                                        <SelosDoCliente
                                                            selo={cliente.selo}
                                                            nomeVip={cliente.selo?.vipNome}
                                                            corVip={cliente.selo?.vipCor}
                                                            size="sm"
                                                        />
                                                    </span>
                                                    {cliente.nomeFantasia && <span className="truncate text-xs text-quaternary">{cliente.nome}</span>}
                                                </div>
                                            </div>
                                        </Table.Cell>
                                        <Table.Cell>
                                            {/* Formatado: a coluna saía em E.164 cru ("5585910032003"), que ninguém lê
                                                nem dita ao telefone. O mascarado já vem pronto do backend. */}
                                            {/* `whitespace-nowrap`: com a máscara, "(85) 91003-2003" cabia em três
                                                linhas nesta coluna e o telefone virava um bloco de texto. Número
                                                quebrado no meio ninguém lê nem dita. */}
                                            <span className="flex items-center gap-1.5 whitespace-nowrap tabular-nums">
                                                {cliente.telefone ? formatPhone(cliente.telefone) : (cliente.telefoneMascarado ?? "—")}
                                                {cliente.temWhatsApp && (
                                                    <MessageChatCircle className="size-4 text-fg-success-primary" aria-label="Recebe WhatsApp" />
                                                )}
                                            </span>
                                        </Table.Cell>
                                        <Table.Cell>
                                            <Badge color="gray" size="sm" type="modern">
                                                {CUSTOMER_TYPE_SHORT_LABELS[cliente.tipo]}
                                            </Badge>
                                        </Table.Cell>
                                        <Table.Cell className="text-tertiary">{cliente.cidade ?? "—"}</Table.Cell>
                                        <Table.Cell className="text-tertiary tabular-nums">{formatarData(cliente.ultimaVisita)}</Table.Cell>
                                        {financeiro && <Table.Cell className="text-tertiary">—</Table.Cell>}
                                    </Table.Row>
                                )}
                            </Table.Body>
                        </Table>
                    </div>

                    {totalPaginas > 1 && <PaginationCardDefault page={page} total={totalPaginas} onPageChange={setPage} />}
                </TableCard.Root>
            )}

            <CustomerFormSheet open={novoAberto} onClose={() => setNovoAberto(false)} onSaved={(id) => navigate(`/clientes/${id}`)} />
            <ImportWizard open={importarAberto} onClose={() => setImportarAberto(false)} />
        </div>
    );
}
