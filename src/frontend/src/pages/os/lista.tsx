// /os · Ordens de serviço (TELAS §3.4, OS-06).
// Desktop: Kanban (padrão) ou Tabela, alternáveis, mais a aba "Fechadas" (Entregue/Cancelado).
// 390 px: FilterBar de status rolável com contadores + cards; sem arrastar — o status muda pelo menu
// do card ou pela tela de detalhe, como manda a tela.
import { useMemo, useState } from "react";
import { keepPreviousData, useQuery, useQueryClient } from "@tanstack/react-query";
import { ClipboardCheck, Columns03, Plus, Rows03, SearchLg } from "@untitledui/icons";
import { useNavigate, useSearchParams } from "react-router";
import { PaginationCardDefault } from "@/components/application/pagination/pagination";
import { MobileList } from "@/components/application/table/mobile-list";
import { Table, TableCard } from "@/components/application/table/table";
import { ButtonTab, ButtonTabs } from "@/components/application/tabs/button-tabs";
import { Button } from "@/components/base/buttons/button";
import { Dropdown } from "@/components/base/dropdown/dropdown";
import { Input } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { SelosDoCliente } from "@/components/features/niveis/selo-de-nivel";
import { OsCard } from "@/components/features/os/os-card";
import { TransicaoSheet } from "@/components/features/os/transicao-sheet";
import { EmptyState, NoResults } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { FilterBar } from "@/components/shared/filter-bar";
import { PlateBadge } from "@/components/shared/plate-badge";
import { Can } from "@/components/shared/role-gate";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { StatusBadge } from "@/components/shared/status-badge";
import { type OsFiltro, osApi, osKeys } from "@/lib/api/os";
import { OPEN_SERVICE_ORDER_STATUSES, type OsResumo, type ServiceOrderOrigin, type ServiceOrderStatus } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { SERVICE_ORDER_ORIGIN_LABELS, SERVICE_ORDER_STATUS_LABELS } from "@/lib/labels/base";
import { dataHora, moneyLabel, prazoRelativo } from "@/lib/labels/os";
import { OsKanbanBoard } from "@/pages/os/kanban";

type Aba = "abertas" | "fechadas";

const ORIGENS: ServiceOrderOrigin[] = ["WalkIn", "Appointment", "Radar", "Portal", "Warranty"];

export default function OsListaPage() {
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const { tenant } = useAuth();
    const [params, setParams] = useSearchParams();

    const aba: Aba = params.get("aba") === "fechadas" ? "fechadas" : "abertas";
    const vista = params.get("vista") === "tabela" ? "tabela" : "kanban";
    const statusFiltro = (params.get("status") ?? "todos") as ServiceOrderStatus | "todos";

    const [busca, setBusca] = useState("");
    const [mecanicoId, setMecanicoId] = useState("");
    const [origem, setOrigem] = useState("");
    const [aguardando, setAguardando] = useState(false);
    const [page, setPage] = useState(1);
    const [transicao, setTransicao] = useState<{ os: OsResumo; para: ServiceOrderStatus } | null>(null);

    function trocarParam(chave: string, valor: string | null) {
        const proximo = new URLSearchParams(params);
        if (valor) proximo.set(chave, valor);
        else proximo.delete(chave);
        setParams(proximo, { replace: true });
        setPage(1);
    }

    const mecanicos = useQuery({
        queryKey: osKeys.mecanicos(tenant?.id),
        queryFn: () => osApi.mecanicos(),
        staleTime: 5 * 60_000,
    });

    const filtro = useMemo<OsFiltro>(
        () => ({
            page,
            pageSize: 20,
            sort: "-atualizadoEm",
            q: busca.trim() || undefined,
            status: aba === "fechadas" ? ["Delivered", "Cancelled"] : statusFiltro === "todos" ? undefined : [statusFiltro],
            fechadas: aba === "fechadas" ? true : undefined,
            mecanicoId: mecanicoId || undefined,
            origem: (origem || undefined) as ServiceOrderOrigin | undefined,
            clienteAguardando: aguardando || undefined,
        }),
        [page, busca, aba, statusFiltro, mecanicoId, origem, aguardando],
    );

    // A tabela e os cards usam a lista paginada; o kanban tem a própria consulta (até 50 por coluna).
    const lista = useQuery({
        queryKey: osKeys.lista(tenant?.id, filtro),
        queryFn: () => osApi.listar(filtro),
        placeholderData: keepPreviousData,
    });

    const itens = lista.data?.items ?? [];
    const total = lista.data?.total ?? 0;
    const totalPaginas = Math.ceil(total / (filtro.pageSize ?? 20));
    const temFiltro = !!filtro.q || statusFiltro !== "todos" || !!mecanicoId || !!origem || aguardando;

    function limpar() {
        setBusca("");
        setMecanicoId("");
        setOrigem("");
        setAguardando(false);
        trocarParam("status", null);
    }

    const mostrarKanban = aba === "abertas" && vista === "kanban";

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-col gap-4 sm:flex-row sm:items-start sm:justify-between">
                <div className="flex flex-col gap-1">
                    <h1 className="text-display-xs font-semibold text-primary">Ordens de serviço</h1>
                    <p className="text-md text-tertiary">{aba === "fechadas" ? "Entregues e canceladas." : "O que está acontecendo na oficina agora."}</p>
                </div>
                <Can permission="os.criar">
                    {/* Alvo grande: é o botão mais apertado do sistema. */}
                    <Button size="xl" iconLeading={Plus} className="min-h-14 sm:min-h-12" href="/os/nova">
                        Nova entrada
                    </Button>
                </Can>
            </header>

            <div className="flex flex-col gap-3">
                <div className="flex flex-wrap items-center justify-between gap-2">
                    <ButtonTabs
                        aria-label="Abertas ou fechadas"
                        selectedKey={aba}
                        onSelectionChange={(key) => trocarParam("aba", key === "fechadas" ? "fechadas" : null)}
                    >
                        <ButtonTab id="abertas">Abertas</ButtonTab>
                        <ButtonTab id="fechadas">Fechadas</ButtonTab>
                    </ButtonTabs>

                    {aba === "abertas" && (
                        <div className="hidden lg:block">
                            <ButtonTabs
                                aria-label="Kanban ou tabela"
                                selectedKey={vista}
                                onSelectionChange={(key) => trocarParam("vista", key === "tabela" ? "tabela" : null)}
                            >
                                <ButtonTab id="kanban">
                                    <Columns03 className="mr-1.5 inline size-4" aria-hidden="true" />
                                    Kanban
                                </ButtonTab>
                                <ButtonTab id="tabela">
                                    <Rows03 className="mr-1.5 inline size-4" aria-hidden="true" />
                                    Tabela
                                </ButtonTab>
                            </ButtonTabs>
                        </div>
                    )}
                </div>

                {aba === "abertas" && (
                    <FilterBar
                        aria-label="Filtrar por status"
                        options={[
                            { id: "todos", label: "Todos" },
                            ...OPEN_SERVICE_ORDER_STATUSES.map((s) => ({ id: s, label: SERVICE_ORDER_STATUS_LABELS[s] })),
                        ]}
                        value={statusFiltro}
                        onChange={(id) => trocarParam("status", id === "todos" ? null : id)}
                        className={mostrarKanban ? "lg:hidden" : undefined}
                    />
                )}

                {/* `linha-de-filtros` (globals.css) dá a MESMA altura a todos os controles. Aqui
                    havia três: campo 40 px, seletores 36 px e o botão 44 px, lado a lado. E
                    `items-end` só disfarçava, alinhando as bases de coisas de tamanhos diferentes. */}
                <div className="linha-de-filtros flex flex-wrap items-center gap-2">
                    <Input
                        aria-label="Buscar OS"
                        icon={SearchLg}
                        size="md"
                        type="search"
                        placeholder="Número, placa ou cliente"
                        value={busca}
                        onChange={(v: string) => {
                            setBusca(v);
                            setPage(1);
                        }}
                        className="w-full sm:w-72"
                    />
                    <Select
                        label="Mecânico"
                        hideLabel
                        size="sm"
                        placeholder="Mecânico"
                        options={[{ id: "", label: "Todos os mecânicos" }, ...(mecanicos.data?.items ?? []).map((m) => ({ id: m.id, label: m.nome }))]}
                        value={mecanicoId}
                        onChange={(id) => {
                            setMecanicoId(id);
                            setPage(1);
                        }}
                        className="w-full sm:w-48"
                    />
                    <Select
                        label="Origem"
                        hideLabel
                        size="sm"
                        placeholder="Origem"
                        options={[{ id: "", label: "Qualquer origem" }, ...ORIGENS.map((o) => ({ id: o, label: SERVICE_ORDER_ORIGIN_LABELS[o] }))]}
                        value={origem}
                        onChange={(id) => {
                            setOrigem(id);
                            setPage(1);
                        }}
                        className="w-full sm:w-44"
                    />
                    <Button
                        size="sm"
                        color={aguardando ? "primary" : "secondary"}
                        onClick={() => {
                            setAguardando((a) => !a);
                            setPage(1);
                        }}
                    >
                        Cliente aguardando
                    </Button>
                </div>
            </div>

            {/* Kanban só no desktop (TELAS §3.4). */}
            {mostrarKanban && (
                <div className="hidden lg:block">
                    <OsKanbanBoard
                        filtro={{ q: filtro.q, mecanicoId: filtro.mecanicoId, origem: filtro.origem, clienteAguardando: filtro.clienteAguardando }}
                    />
                </div>
            )}

            <div className={mostrarKanban ? "lg:hidden" : undefined}>
                {lista.isError ? (
                    <ErrorState error={lista.error} onRetry={() => lista.refetch()} isRetrying={lista.isFetching} />
                ) : lista.isLoading ? (
                    <SkeletonList count={5} variant="row" />
                ) : itens.length === 0 ? (
                    temFiltro ? (
                        <NoResults onClear={limpar} description="Tente outro número, placa ou cliente." />
                    ) : (
                        <EmptyState
                            icon={ClipboardCheck}
                            title="Nenhuma OS ainda"
                            description="Dê a primeira entrada em menos de 1 minuto."
                            action={{ label: "Nova entrada", href: "/os/nova", icon: Plus }}
                        />
                    )
                ) : (
                    <TableCard.Root>
                        {/* Celular: cards com o botão contextual de status (sem arrastar — TELAS §3.4). */}
                        <MobileList
                            items={itens}
                            getKey={(o) => o.id}
                            onOpen={(o) => navigate(`/os/${o.id}`)}
                            getLabel={(o) => `Abrir OS #${o.numero}`}
                            actions={(os) =>
                                aba === "abertas" ? (
                                    <Dropdown.Root>
                                        <Dropdown.DotsButton aria-label={`Mudar status da OS #${os.numero}`} />
                                        <Dropdown.Popover className="w-min">
                                            <Dropdown.Menu onAction={(key) => setTransicao({ os, para: String(key) as ServiceOrderStatus })}>
                                                {OPEN_SERVICE_ORDER_STATUSES.filter((s) => s !== os.status).map((s) => (
                                                    <Dropdown.Item key={s} id={s}>
                                                        <span className="pr-4">{SERVICE_ORDER_STATUS_LABELS[s]}</span>
                                                    </Dropdown.Item>
                                                ))}
                                            </Dropdown.Menu>
                                        </Dropdown.Popover>
                                    </Dropdown.Root>
                                ) : null
                            }
                        >
                            {(os) => <OsCard os={os} showTotal className="w-full" />}
                        </MobileList>

                        <div className="hidden md:block">
                            <Table aria-label="Ordens de serviço" onRowAction={(key) => navigate(`/os/${key}`)}>
                                <Table.Header>
                                    <Table.Head id="numero" label="OS" isRowHeader />
                                    <Table.Head id="veiculo" label="Veículo" className="w-full" />
                                    <Table.Head id="cliente" label="Cliente" />
                                    <Table.Head id="status" label="Status" />
                                    <Table.Head id="mecanico" label="Mecânico" />
                                    <Table.Head id="prazo" label="Prazo" />
                                    <Table.Head id="total" label="Total" />
                                    <Table.Head id="atualizado" label="Atualizado" />
                                </Table.Header>
                                <Table.Body items={itens}>
                                    {(os: OsResumo) => (
                                        <Table.Row id={os.id} className="cursor-pointer">
                                            <Table.Cell>
                                                <span className="font-medium text-primary tabular-nums">#{os.numero}</span>
                                            </Table.Cell>
                                            <Table.Cell>
                                                <div className="flex items-center gap-2">
                                                    <PlateBadge plate={os.veiculo.placa} format={os.veiculo.formatoPlaca} size="sm" />
                                                    <span className="truncate text-primary">{os.veiculo.familia || os.veiculo.modelo}</span>
                                                </div>
                                            </Table.Cell>
                                            <Table.Cell className="text-tertiary">
                                                <span className="flex min-w-0 flex-wrap items-center gap-2">
                                                    <span className="min-w-0 truncate">{os.cliente.nome}</span>
                                                    {/* Selo embutido no DTO da lista (API §25) — zero chamada por linha. */}
                                                    <SelosDoCliente
                                                        selo={os.cliente.selo}
                                                        nomeVip={os.cliente.selo?.vipNome}
                                                        corVip={os.cliente.selo?.vipCor}
                                                        size="sm"
                                                    />
                                                </span>
                                            </Table.Cell>
                                            <Table.Cell>
                                                <StatusBadge status={os.status} size="sm" />
                                            </Table.Cell>
                                            <Table.Cell className="text-tertiary">{os.mecanico?.nome ?? "—"}</Table.Cell>
                                            <Table.Cell className={os.atrasada ? "text-error-primary" : "text-tertiary"}>{prazoRelativo(os.prazo)}</Table.Cell>
                                            <Table.Cell className="text-tertiary tabular-nums">{os.total > 0 ? moneyLabel(os.total) : "—"}</Table.Cell>
                                            <Table.Cell className="text-tertiary tabular-nums">{dataHora(os.atualizadoEm)}</Table.Cell>
                                        </Table.Row>
                                    )}
                                </Table.Body>
                            </Table>
                        </div>

                        {totalPaginas > 1 && <PaginationCardDefault page={page} total={totalPaginas} onPageChange={setPage} />}
                    </TableCard.Root>
                )}
            </div>

            {transicao && (
                <TransicaoSheet
                    open
                    onClose={() => setTransicao(null)}
                    osId={transicao.os.id}
                    osNumero={transicao.os.numero}
                    de={transicao.os.status}
                    para={transicao.para}
                    onConcluido={() => queryClient.invalidateQueries({ queryKey: osKeys.todas(tenant?.id) })}
                />
            )}
        </div>
    );
}
