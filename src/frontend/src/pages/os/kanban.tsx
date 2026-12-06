// Quadro Kanban das OS abertas (TELAS §3.4). Exportado de duas formas:
// · `OsKanbanBoard` — o quadro, embutido na página /os quando a vista é kanban;
// · default `OsKanbanPage` — a rota /os/kanban, para quem quer o quadro em tela cheia.
//
// Arrastar chama `POST /api/os/{id}/transicao`. Transição que exige dado (Pronto, Entregue, Cancelar)
// abre a `TransicaoSheet`; inválida mostra os `motivos[]` que o servidor devolve.
// Só desktop: no celular a página /os usa cards (a tela de origem é explícita sobre isso).
import { useMemo, useState } from "react";
import { useNavigate } from "react-router";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Button } from "@/components/base/buttons/button";
import { OsCard } from "@/components/features/os/os-card";
import { TransicaoSheet } from "@/components/features/os/transicao-sheet";
import { ErrorState } from "@/components/shared/error-state";
import { Kanban, type KanbanColumn } from "@/components/shared/kanban";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { type KanbanColuna, osApi, osKeys } from "@/lib/api/os";
import { OPEN_SERVICE_ORDER_STATUSES, type OsResumo, type ServiceOrderStatus } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { SERVICE_ORDER_STATUS_LABELS } from "@/lib/labels/base";

/** Transições que não dão para resolver num arraste: pedem motivo, conferência ou tela própria. */
const PRECISA_DE_TELA: ServiceOrderStatus[] = ["Cancelled", "Delivered"];

/** Cor da barrinha de cada coluna (só tokens). */
const ACENTOS: Partial<Record<ServiceOrderStatus, string>> = {
    Contact: "bg-fg-quaternary",
    Scheduled: "bg-fg-brand-secondary",
    CheckedIn: "bg-brand-solid",
    Diagnosing: "bg-fg-brand-primary",
    QuoteSent: "bg-fg-warning-primary",
    Approved: "bg-fg-brand-secondary",
    InProgress: "bg-brand-solid",
    WaitingParts: "bg-fg-warning-secondary",
    Ready: "bg-fg-success-primary",
};

export interface OsKanbanBoardProps {
    filtro?: { q?: string; mecanicoId?: string; origem?: string; clienteAguardando?: boolean };
}

export function OsKanbanBoard({ filtro = {} }: OsKanbanBoardProps) {
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const { tenant, can } = useAuth();
    const [transicao, setTransicao] = useState<{ os: OsResumo; para: ServiceOrderStatus } | null>(null);

    const consulta = useQuery({
        queryKey: osKeys.kanban(tenant?.id, filtro as Record<string, unknown>),
        queryFn: () => osApi.kanban(filtro as Parameters<typeof osApi.kanban>[0]),
        refetchInterval: 60_000,
    });

    const colunas = useMemo<KanbanColumn<OsResumo>[]>(() => {
        const vindas = consulta.data?.colunas ?? [];
        const porStatus = new Map<ServiceOrderStatus, KanbanColuna>(vindas.map((c) => [c.status, c]));
        // Ordem fixa dos 9 status abertos: coluna sem OS continua visível (o pátio lê o vazio também).
        return OPEN_SERVICE_ORDER_STATUSES.map((status) => {
            const coluna = porStatus.get(status);
            const itens = coluna?.itens ?? [];
            const atrasadas = itens.filter((o) => o.atrasada).length;
            return {
                id: status,
                label: SERVICE_ORDER_STATUS_LABELS[status],
                total: coluna?.total ?? 0,
                items: itens,
                hint: atrasadas ? `${atrasadas} atrasada${atrasadas > 1 ? "s" : ""}` : undefined,
                accentClassName: ACENTOS[status],
            };
        });
    }, [consulta.data]);

    function mover(os: OsResumo, destino: string) {
        const para = destino as ServiceOrderStatus;
        if (PRECISA_DE_TELA.includes(para)) {
            if (para === "Delivered") {
                navigate(`/os/${os.id}/entrega`);
                return;
            }
            setTransicao({ os, para });
            return;
        }
        setTransicao({ os, para });
    }

    if (consulta.isError) return <ErrorState error={consulta.error} onRetry={() => consulta.refetch()} isRetrying={consulta.isFetching} />;
    if (consulta.isLoading) return <SkeletonList count={4} variant="card" />;

    const vazio = colunas.every((c) => c.items.length === 0);

    return (
        <div className="flex flex-col gap-3">
            <Kanban
                columns={colunas}
                getKey={(os) => os.id}
                renderItem={(os) => <OsCard os={os} hideStatus />}
                onOpen={(os) => navigate(`/os/${os.id}`)}
                onMove={can("os.ver") ? mover : undefined}
                emptyColumnLabel="Nada nesta etapa"
            />

            {vazio && (
                <p className="rounded-xl bg-secondary p-4 text-center text-sm text-tertiary">
                    Nenhuma OS aberta. Dê a primeira entrada em menos de 1 minuto.{" "}
                    <Button size="sm" color="link-color" href="/os/nova">
                        Nova entrada
                    </Button>
                </p>
            )}

            {transicao && (
                <TransicaoSheet
                    open
                    onClose={() => setTransicao(null)}
                    osId={transicao.os.id}
                    osNumero={transicao.os.numero}
                    de={transicao.os.status}
                    para={transicao.para}
                    onConcluido={() => {
                        queryClient.invalidateQueries({ queryKey: osKeys.todas(tenant?.id) });
                    }}
                />
            )}
        </div>
    );
}

export default function OsKanbanPage() {
    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-col gap-1">
                <h1 className="text-display-xs font-semibold text-primary">Quadro das OS</h1>
                <p className="text-md text-tertiary">Arraste para mudar o status. No celular, use a lista.</p>
            </header>

            {/* Em telas pequenas o quadro não cabe: manda para a lista, que é feita para o toque. */}
            <div className="lg:hidden">
                <p className="rounded-xl bg-secondary p-4 text-sm text-tertiary">
                    O quadro é feito para a tela do computador.{" "}
                    <Button size="sm" color="link-color" href="/os">
                        Abrir a lista
                    </Button>
                </p>
            </div>
            <div className="hidden lg:block">
                <OsKanbanBoard />
            </div>
        </div>
    );
}
