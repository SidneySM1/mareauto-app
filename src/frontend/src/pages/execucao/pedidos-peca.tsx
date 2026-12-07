// /patio/pedidos · Fila de pedidos de peça (API §9 `GET /api/execucao/pedidos-peca`; EXE-04).
//
// É a tela do ESTOQUISTA (ou da recepção, quando não há estoquista): a lista do que o pátio está
// esperando, bloqueante primeiro, com um botão por etapa — Separar → Entregar. O "Entregar" do último
// pedido bloqueante é o que devolve a OS para execução (T25), e por isso o aviso aparece no toast.
//
// Fica fora do Pátio de propósito: o card do mecânico já tem informação suficiente, e misturar a fila
// do balcão ali deixaria a tela do carro mais confusa.
import { useState } from "react";
import { useNavigate } from "react-router";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft, Package } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { FilterBar } from "@/components/shared/filter-bar";
import { PlateBadge } from "@/components/shared/plate-badge";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { errorMessage } from "@/lib/api";
import { type PedidoDePeca, execucaoApi, execucaoKeys } from "@/lib/api/execucao";
import type { PartRequestStatus } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { PART_REQUEST_STATUS_COLORS, PART_REQUEST_STATUS_LABELS } from "@/lib/labels/execucao";
import { notify } from "@/lib/notify";
import { cx } from "@/utils/cx";

type Aba = "abertos" | "Requested" | "Picked" | "Delivered";

const ABAS: Aba[] = ["abertos", "Requested", "Picked", "Delivered"];

const ROTULO: Record<Aba, string> = {
    abertos: "Em aberto",
    Requested: "Pedidas",
    Picked: "Separadas",
    Delivered: "Entregues",
};

export default function PedidosDePecaPage() {
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const { tenant } = useAuth();

    const [aba, setAba] = useState<Aba>("abertos");
    const status = aba === "abertos" ? undefined : (aba as PartRequestStatus);

    const consulta = useQuery({
        queryKey: execucaoKeys.fila(tenant?.id, { status, pageSize: 100 }),
        queryFn: () => execucaoApi.fila({ status, pageSize: 100 }),
        refetchInterval: 60_000,
    });

    const mudar = useMutation({
        mutationFn: ({ pedido, para }: { pedido: PedidoDePeca; para: PartRequestStatus }) =>
            execucaoApi.atualizarPedido(pedido.id, { status: para }),
        onSuccess: async (resposta, { pedido, para }) => {
            notify.success(
                para === "Delivered" ? "Peça entregue ao mecânico" : `Peça marcada como ${PART_REQUEST_STATUS_LABELS[para].toLowerCase()}`,
                resposta.transicao === "T25"
                    ? `A OS #${pedido.osNumero ?? ""} voltou para execução.`
                    : pedido.descricao,
            );
            await queryClient.invalidateQueries({ queryKey: execucaoKeys.todas(tenant?.id) });
            await queryClient.invalidateQueries({ queryKey: ["os", tenant?.id ?? null] });
        },
        onError: (error) => notify.warning("Não deu para atualizar o pedido", errorMessage(error, "Tente de novo.")),
    });

    const itens = consulta.data?.items ?? [];

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-wrap items-start justify-between gap-3">
                <div>
                    <h1 className="text-display-xs font-semibold text-primary">Pedidos de peça</h1>
                    <p className="text-md text-tertiary">O que o pátio está esperando. Os que param o carro vêm primeiro.</p>
                </div>
                <Button size="md" color="secondary" className="min-h-11" iconLeading={ArrowLeft} href="/patio">
                    Voltar ao pátio
                </Button>
            </header>

            <FilterBar
                aria-label="Situação dos pedidos"
                options={ABAS.map((a) => ({ id: a, label: ROTULO[a] }))}
                value={aba}
                onChange={(id) => setAba(id as Aba)}
            />

            {consulta.isError ? (
                <ErrorState error={consulta.error} onRetry={() => consulta.refetch()} isRetrying={consulta.isFetching} />
            ) : consulta.isLoading ? (
                <SkeletonList count={4} />
            ) : itens.length === 0 ? (
                <EmptyState
                    icon={Package}
                    title="Nenhum pedido nesta situação"
                    description="Quando um mecânico pedir peça, ela aparece aqui na hora."
                />
            ) : (
                <ul className="flex flex-col gap-3">
                    {itens.map((pedido) => (
                        <li
                            key={pedido.id}
                            className={cx(
                                "flex flex-col gap-3 rounded-xl bg-primary p-4 ring-1 ring-secondary ring-inset sm:flex-row sm:items-center",
                                pedido.urgencia === "Blocking" && pedido.status !== "Delivered" && "ring-error",
                            )}
                        >
                            <div className="min-w-0 flex-1">
                                <div className="flex flex-wrap items-center gap-2">
                                    <PlateBadge plate={pedido.veiculo?.placa} format={pedido.veiculo?.formatoPlaca} size="sm" />
                                    {pedido.osNumero && <span className="text-xs text-quaternary tabular-nums">OS #{pedido.osNumero}</span>}
                                    <Badge color={PART_REQUEST_STATUS_COLORS[pedido.status]} size="sm">
                                        {pedido.statusRotulo}
                                    </Badge>
                                    {pedido.urgencia === "Blocking" && (
                                        <Badge color="error" size="sm">
                                            Para o serviço
                                        </Badge>
                                    )}
                                </div>
                                <p className="mt-1.5 text-md font-semibold text-primary">
                                    {pedido.quantidade > 1 ? `${pedido.quantidade}× ` : ""}
                                    {pedido.descricao}
                                </p>
                                <p className="text-xs text-tertiary">
                                    {pedido.solicitanteNome ? `Pedida por ${pedido.solicitanteNome}` : "Pedida pelo pátio"}
                                    {pedido.clienteNome ? ` · ${pedido.clienteNome}` : ""}
                                    {pedido.nota ? ` · ${pedido.nota}` : ""}
                                </p>
                            </div>

                            <div className="flex shrink-0 flex-wrap gap-2">
                                {pedido.status === "Requested" && (
                                    <Button
                                        size="lg"
                                        color="secondary"
                                        className="min-h-14"
                                        isLoading={mudar.isPending}
                                        onClick={() => mudar.mutate({ pedido, para: "Picked" })}
                                    >
                                        Separei
                                    </Button>
                                )}
                                {(pedido.status === "Requested" || pedido.status === "Picked") && (
                                    <>
                                        <Button
                                            size="lg"
                                            className="min-h-14"
                                            isLoading={mudar.isPending}
                                            onClick={() => mudar.mutate({ pedido, para: "Delivered" })}
                                        >
                                            Entreguei
                                        </Button>
                                        <Button
                                            size="lg"
                                            color="tertiary-destructive"
                                            className="min-h-14"
                                            isLoading={mudar.isPending}
                                            onClick={() => mudar.mutate({ pedido, para: "Cancelled" })}
                                        >
                                            Cancelar
                                        </Button>
                                    </>
                                )}
                                <Button
                                    size="lg"
                                    color="link-gray"
                                    className="min-h-14"
                                    onClick={() => navigate(`/os/${pedido.osId}?aba=execucao`)}
                                >
                                    Abrir OS
                                </Button>
                            </div>
                        </li>
                    ))}
                </ul>
            )}
        </div>
    );
}
