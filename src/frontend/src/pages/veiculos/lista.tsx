// /veiculos · Veículos (TELAS §3.15). Tabela no desktop (placa, logo + família + ano, cliente, km,
// última visita) e cards no celular. Busca única que casa placa nos dois formatos, modelo, família,
// final do chassi e nome do cliente (VEI-01).
import { useEffect, useState } from "react";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { Car01, Plus, SearchLg } from "@untitledui/icons";
import { useNavigate } from "react-router";
import { PaginationCardDefault } from "@/components/application/pagination/pagination";
import { Table, TableCard } from "@/components/application/table/table";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { EmptyState, NoResults } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { FilterBar } from "@/components/shared/filter-bar";
import { PlateBadge } from "@/components/shared/plate-badge";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { VehicleAvatar } from "@/components/shared/vehicle-avatar";
import { VehicleCard, VehicleStatusBadge } from "@/components/shared/vehicle-card";
import type { VehicleStatus } from "@/lib/api/types";
import { type VeiculoDaLista, veiculosApi, veiculosKeys } from "@/lib/api/veiculos";
import { useAuth } from "@/lib/auth";
import { VEHICLE_STATUS_COLORS, VEHICLE_STATUS_LABELS } from "@/lib/labels/veiculos";
import { formatKm } from "@/utils/km";

const FILTROS: { id: VehicleStatus | "todos"; label: string }[] = [
    { id: "Active", label: "Ativos" },
    { id: "Sold", label: "Vendidos" },
    { id: "Inactive", label: "Inativos" },
    { id: "todos", label: "Todos" },
];

const PAGE_SIZE = 20;

export default function VeiculosListaPage() {
    const navigate = useNavigate();
    const { tenant, can } = useAuth();
    const tenantId = tenant?.id ?? null;

    const [busca, setBusca] = useState("");
    const [termo, setTermo] = useState("");
    const [status, setStatus] = useState<VehicleStatus | "todos">("Active");
    const [page, setPage] = useState(1);

    // Debounce: cada tecla não vira uma consulta (a lista pode ter milhares de veículos).
    useEffect(() => {
        const t = setTimeout(() => {
            setTermo(busca.trim());
            setPage(1);
        }, 300);
        return () => clearTimeout(t);
    }, [busca]);

    const params = { q: termo || undefined, status: status === "todos" ? ("" as const) : status, page, pageSize: PAGE_SIZE };

    const lista = useQuery({
        queryKey: veiculosKeys.lista(tenantId, params),
        queryFn: () => veiculosApi.listar(params),
        placeholderData: keepPreviousData,
    });

    const itens = lista.data?.items ?? [];
    const total = lista.data?.total ?? 0;
    const podeEditar = can("veiculos.editar");

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-col gap-4 lg:flex-row lg:items-start lg:justify-between">
                <div className="flex flex-col gap-1">
                    <h1 className="text-display-xs font-semibold text-primary">Veículos</h1>
                    <p className="text-md text-tertiary">Todos os carros e motos que já passaram pela oficina.</p>
                </div>
                {podeEditar && (
                    <Button size="lg" className="min-h-11" iconLeading={Plus} href="/veiculos/novo">
                        Novo veículo
                    </Button>
                )}
            </header>

            <FilterBar
                aria-label="Situação do veículo"
                options={FILTROS}
                value={status}
                onChange={(id) => {
                    setStatus(id as VehicleStatus | "todos");
                    setPage(1);
                }}
            >
                <Input
                    aria-label="Buscar veículo"
                    placeholder="Placa, modelo, chassi ou cliente"
                    value={busca}
                    onChange={(v: string) => setBusca(v)}
                    icon={SearchLg}
                    size="md"
                    className="w-full sm:w-80"
                />
            </FilterBar>

            {lista.isError ? (
                <ErrorState error={lista.error} onRetry={() => lista.refetch()} isRetrying={lista.isFetching} />
            ) : lista.isLoading ? (
                <>
                    <SkeletonList count={4} variant="row" className="hidden md:block" />
                    <SkeletonList count={4} card={{ media: "left", lines: 2 }} className="md:hidden" />
                </>
            ) : itens.length === 0 ? (
                termo || status !== "Active" ? (
                    <NoResults
                        onClear={() => {
                            setBusca("");
                            setStatus("Active");
                        }}
                        description="Tente a placa sem hífen, o final do chassi ou o nome do cliente."
                    />
                ) : (
                    <EmptyState
                        icon={Car01}
                        title="Nenhum veículo cadastrado ainda"
                        description="O veículo nasce no cadastro ou na primeira entrada na oficina."
                        action={podeEditar ? { label: "Cadastrar veículo", href: "/veiculos/novo", icon: Plus } : undefined}
                    />
                )
            ) : (
                <>
                    {/* Celular: cards com a prévia do modelo, que é como a recepção reconhece o carro. */}
                    <div className="md:hidden">
                        <div className="flex flex-col gap-3">
                            {itens.map((linha) => (
                                <VehicleCard
                                    key={linha.veiculo.id}
                                    vehicle={linha.veiculo}
                                    customer={linha.cliente}
                                    linkToFicha
                                    badge={
                                        linha.status !== "Active" ? (
                                            <VehicleStatusBadge label={VEHICLE_STATUS_LABELS[linha.status]} color={VEHICLE_STATUS_COLORS[linha.status]} />
                                        ) : undefined
                                    }
                                    footer={<UltimaVisita data={linha.ultimaVisita} />}
                                />
                            ))}
                        </div>
                    </div>

                    {/* Desktop: tabela densa. */}
                    <TableCard.Root className="hidden md:block">
                        <TableCard.Header title="Veículos" badge={`${total}`} />
                        <Table aria-label="Veículos">
                            <Table.Header>
                                <Table.Head id="placa" label="Placa" isRowHeader className="w-36" />
                                <Table.Head id="veiculo" label="Veículo" />
                                <Table.Head id="cliente" label="Cliente" />
                                <Table.Head id="km" label="Km" className="w-28" />
                                <Table.Head id="visita" label="Última visita" className="w-36" />
                            </Table.Header>
                            <Table.Body items={itens}>
                                {(linha: VeiculoDaLista) => (
                                    <Table.Row id={linha.veiculo.id} onAction={() => navigate(`/veiculos/${linha.veiculo.id}`)} className="cursor-pointer">
                                        <Table.Cell>
                                            <PlateBadge plate={linha.veiculo.placa} format={linha.veiculo.formatoPlaca} size="sm" />
                                        </Table.Cell>
                                        <Table.Cell>
                                            <div className="flex items-center gap-2.5">
                                                {/* Retrato do carro no lugar da bandeira solta: a
                                                    marca virou selo do avatar, e quem tem foto de
                                                    entrada aparece com o carro do cliente. */}
                                                <VehicleAvatar
                                                    fotoUrl={linha.fotoUrl}
                                                    fotos={linha.fotos}
                                                    category={linha.veiculo.categoria}
                                                    brand={linha.veiculo.marca}
                                                    logoUrl={linha.veiculo.logoUrl}
                                                    descricao={descricaoDoVeiculo(linha)}
                                                />
                                                <div className="min-w-0">
                                                    <p className="truncate text-sm font-medium text-primary">
                                                        {linha.veiculo.marca} {linha.veiculo.familia || linha.veiculo.modelo}
                                                        {linha.veiculo.anoModelo ? ` ${linha.veiculo.anoModelo}` : ""}
                                                    </p>
                                                    {linha.status !== "Active" && (
                                                        <span className="text-xs text-tertiary">{VEHICLE_STATUS_LABELS[linha.status]}</span>
                                                    )}
                                                </div>
                                            </div>
                                        </Table.Cell>
                                        <Table.Cell className="text-sm text-tertiary">{linha.cliente?.nome ?? "—"}</Table.Cell>
                                        <Table.Cell className="text-sm text-tertiary tabular-nums">{formatKm(linha.veiculo.kmAtual)}</Table.Cell>
                                        <Table.Cell className="text-sm text-tertiary">
                                            <UltimaVisita data={linha.ultimaVisita} />
                                        </Table.Cell>
                                    </Table.Row>
                                )}
                            </Table.Body>
                        </Table>
                        <PaginationCardDefault page={page} total={Math.max(1, Math.ceil(total / PAGE_SIZE))} onPageChange={setPage} />
                    </TableCard.Root>

                    {/* Paginação do celular fica fora do card da tabela. */}
                    {total > PAGE_SIZE && (
                        <div className="md:hidden">
                            <PaginationCardDefault page={page} total={Math.max(1, Math.ceil(total / PAGE_SIZE))} onPageChange={setPage} />
                        </div>
                    )}
                </>
            )}
        </div>
    );
}

/** "Honda Civic 2008" — o que o leitor de tela lê no avatar e o título do popover. */
function descricaoDoVeiculo(linha: VeiculoDaLista) {
    const { marca, familia, modelo, anoModelo } = linha.veiculo;
    return [marca, familia || modelo, anoModelo].filter(Boolean).join(" ");
}

function UltimaVisita({ data }: { data: string | null }) {
    if (!data) return <span className="text-quaternary">Sem visita</span>;
    return <span>{new Date(data).toLocaleDateString("pt-BR")}</span>;
}
