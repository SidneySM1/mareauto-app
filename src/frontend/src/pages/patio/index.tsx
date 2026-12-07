// /patio · O "Meu dia" do mecânico (TELAS §3.3; EXE-01).
//
// Esta é a tela mais física do sistema: o mecânico está de pé, de luva, com o celular numa bancada
// suja, e precisa decidir em um toque. Tudo aqui vem dessa restrição:
//   · um card por carro, pouca informação, texto grande;
//   · UM botão primário de 56 px, e QUAL botão é decisão do servidor (API §9 `acaoPrimaria`) — a tela
//     nunca oferece uma ação que o servidor vai recusar;
//   · filtro segmentado Hoje | Todas | Aguardando peças, e nada mais;
//   · gerente/dono/recepção veem o pátio inteiro (`execucao.patio_geral`) com filtro por mecânico e
//     os chips de carga ("João 4 · Pedro 2").
//
// O relógio é SEMPRE o do servidor (RN-21): o card recebe `inicioEm` e conta a partir dele.
import { useMemo, useState } from "react";
import { useNavigate } from "react-router";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Package, RefreshCw01, Tool02 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { Select } from "@/components/base/select/select";
import { PartRequestSheet } from "@/components/features/execucao/part-request-sheet";
import { PatioCard } from "@/components/features/execucao/patio-card";
import { PauseReasonSheet } from "@/components/features/execucao/pause-reason-sheet";
import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { FilterBar } from "@/components/shared/filter-bar";
import { SkeletonCard } from "@/components/shared/skeleton-card";
import { ApiError, errorMessage } from "@/lib/api";
import { type AcaoPatio, type PatioCard as PatioCardDados, type PatioFiltro, execucaoApi, execucaoKeys } from "@/lib/api/execucao";
import { osApi, osKeys } from "@/lib/api/os";
import { useAuth } from "@/lib/auth";
import { PATIO_EMPTY_LABELS, PATIO_FILTER_LABELS } from "@/lib/labels/execucao";
import { notify } from "@/lib/notify";

const FILTROS: PatioFiltro[] = ["hoje", "todas", "aguardando_pecas"];

export default function PatioPage() {
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const { tenant, can } = useAuth();

    const [filtro, setFiltro] = useState<PatioFiltro>("hoje");
    const [mecanicoId, setMecanicoId] = useState<string | null>(null);
    const [pausando, setPausando] = useState<PatioCardDados | null>(null);
    const [pedindoPeca, setPedindoPeca] = useState<PatioCardDados | null>(null);
    const [osEmAcao, setOsEmAcao] = useState<string | null>(null);

    const patioGeral = can("execucao.patio_geral");
    // Recepção vê o pátio, mas não aponta tempo: para ela a tela é leitura (TELAS §3.3).
    const podeAgir = can("execucao.apontar");

    const consulta = useQuery({
        queryKey: execucaoKeys.patio(tenant?.id, filtro, mecanicoId),
        queryFn: () => execucaoApi.patio(filtro, mecanicoId),
        // O pátio muda enquanto a tela está aberta (outro mecânico inicia, o estoque entrega peça).
        refetchInterval: 60_000,
    });

    // Ponte de leitura já existente no módulo `os` (GET /api/equipe) — não criamos outra.
    const mecanicos = useQuery({
        queryKey: osKeys.mecanicos(tenant?.id),
        queryFn: () => osApi.mecanicos(),
        enabled: patioGeral,
        staleTime: 5 * 60_000,
    });

    const cards = consulta.data?.itens ?? [];
    const cargas = consulta.data?.cargas ?? [];

    const opcoesDeMecanico = useMemo(
        () => [
            { id: "", label: "Todos os mecânicos" },
            ...(mecanicos.data?.items ?? []).map((m) => ({ id: m.id, label: m.nome })),
        ],
        [mecanicos.data],
    );

    async function recarregar() {
        await queryClient.invalidateQueries({ queryKey: execucaoKeys.todas(tenant?.id) });
    }

    const acao = useMutation({
        mutationFn: async ({ card, acao }: { card: PatioCardDados; acao: AcaoPatio }) => {
            if (acao === "iniciar") return { tipo: acao, dados: await execucaoApi.iniciar(card.os.id) };
            if (acao === "retomar") return { tipo: acao, dados: await execucaoApi.retomar(card.os.id) };
            if (acao === "marcar_pronto") return { tipo: acao, dados: await execucaoApi.marcarPronto(card.os.id) };
            return { tipo: acao, dados: null };
        },
        onMutate: ({ card }) => setOsEmAcao(card.os.id),
        onSettled: () => setOsEmAcao(null),
        onSuccess: async (resultado, { card }) => {
            if (resultado.tipo === "iniciar" || resultado.tipo === "retomar") {
                const dados = resultado.dados as Awaited<ReturnType<typeof execucaoApi.iniciar>>;
                if (dados.fechouAnterior?.osNumero) {
                    notify.warning(
                        `Cronômetro da OS #${dados.fechouAnterior.osNumero} foi parado`,
                        "Só é possível ter um serviço em andamento por vez.",
                    );
                }
                notify.success(`Serviço iniciado · OS #${card.os.numero}`);
            } else if (resultado.tipo === "marcar_pronto") {
                notify.success(`OS #${card.os.numero} marcada como pronta`, "A recepção e o cliente foram avisados.");
            }
            await recarregar();
        },
        onError: (error, { card }) => {
            const motivos = error instanceof ApiError ? (error.data?.motivos as string[] | undefined) : undefined;
            notify.warning(
                `Não deu para concluir na OS #${card.os.numero}`,
                motivos?.length ? motivos[0] : errorMessage(error, "Tente de novo."),
            );
        },
    });

    function executar(card: PatioCardDados, qual: AcaoPatio) {
        if (qual === "pausar") {
            setPausando(card);
            return;
        }
        if (qual === "ver") {
            navigate(`/os/${card.os.id}?aba=execucao`);
            return;
        }
        acao.mutate({ card, acao: qual });
    }

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-wrap items-start justify-between gap-3">
                <div>
                    <h1 className="text-display-xs font-semibold text-primary">Pátio</h1>
                    <p className="text-md text-tertiary">
                        {patioGeral ? "Os carros na oficina e quem está com cada um." : "Os carros que estão com você."}
                    </p>
                </div>
                <div className="flex gap-2">
                    {can("execucao.separar_peca") && (
                        <Button size="md" color="secondary" className="min-h-11" iconLeading={Package} href="/patio/pedidos">
                            Pedidos de peça
                        </Button>
                    )}
                    <Button
                        size="md"
                        color="tertiary"
                        className="min-h-11"
                        iconLeading={RefreshCw01}
                        isLoading={consulta.isFetching && !consulta.isLoading}
                        onClick={() => recarregar()}
                    >
                        Atualizar
                    </Button>
                </div>
            </header>

            <FilterBar
                aria-label="Filtro do pátio"
                options={FILTROS.map((f) => ({ id: f, label: PATIO_FILTER_LABELS[f] }))}
                value={filtro}
                onChange={(id) => setFiltro(id as PatioFiltro)}
            >
                {patioGeral && (
                    <div className="flex flex-col gap-2 sm:items-end">
                        <Select
                            label="Mecânico"
                            hideLabel
                            size="sm"
                            className="sm:w-56"
                            options={opcoesDeMecanico}
                            value={mecanicoId ?? ""}
                            onChange={(valor) => setMecanicoId(valor || null)}
                        />
                        {cargas.length > 0 && (
                            <p className="text-xs text-tertiary">
                                {cargas.map((c) => `${c.nome.split(" ")[0]} ${c.abertas}`).join(" · ")}
                            </p>
                        )}
                    </div>
                )}
            </FilterBar>

            {consulta.isError ? (
                <ErrorState error={consulta.error} onRetry={() => consulta.refetch()} isRetrying={consulta.isFetching} />
            ) : consulta.isLoading ? (
                <div className="grid gap-4 xl:grid-cols-2">
                    {[0, 1, 2].map((i) => (
                        <SkeletonCard key={i} lines={2} chips={3} buttons={1} />
                    ))}
                </div>
            ) : cards.length === 0 ? (
                <EmptyState
                    icon={Tool02}
                    title={PATIO_EMPTY_LABELS[filtro].title}
                    description={PATIO_EMPTY_LABELS[filtro].description}
                    action={filtro !== "todas" ? { label: "Ver todas", onClick: () => setFiltro("todas") } : undefined}
                />
            ) : (
                <div className="grid gap-4 xl:grid-cols-2">
                    {cards.map((card) => (
                        <PatioCard
                            key={card.os.id}
                            card={card}
                            telefone={card.os.cliente.telefone}
                            readOnly={!podeAgir}
                            isBusy={osEmAcao === card.os.id}
                            onAcao={(qual) => executar(card, qual)}
                            onPedirPeca={() => setPedindoPeca(card)}
                            onChecklist={() => navigate(`/os/${card.os.id}?aba=execucao#checklists`)}
                            onFotos={() => navigate(`/os/${card.os.id}?aba=fotos`)}
                            onAbrirOs={() => navigate(`/os/${card.os.id}`)}
                        />
                    ))}
                </div>
            )}

            <PauseReasonSheet
                open={!!pausando}
                onClose={() => setPausando(null)}
                osId={pausando?.os.id ?? ""}
                osNumero={pausando?.os.numero}
                onPaused={() => recarregar()}
                onPedirPeca={() => setPedindoPeca(pausando)}
            />

            <PartRequestSheet
                open={!!pedindoPeca}
                onClose={() => setPedindoPeca(null)}
                osId={pedindoPeca?.os.id ?? ""}
                osNumero={pedindoPeca?.os.numero}
            />
        </div>
    );
}
