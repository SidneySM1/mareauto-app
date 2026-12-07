// Aba "Garantias" do detalhe da OS (TELAS §3.6; OS-07), registrada em `pages/garantias/routes.tsx`
// com `registerOsTab({ key: "garantias", label: "Garantias", order: 80 })`.
//
// Duas listas, porque são duas perguntas diferentes: "o que ESTA OS garantiu" (sai na entrega) e "o
// que mais este carro tem de garantia" (é o que se aciona quando o cliente volta). O botão "Abrir
// retorno" chama `POST /api/os/{id}/garantia/abrir` (do módulo `os`) e navega para o wizard de Nova
// entrada já com `?garantia=&itens=`; quando a OS nasce, o módulo `garantia` registra o acionamento e
// publica `warranty.claimed`.
//
// O elemento registrado não recebe props (o registro guarda um ReactNode): o `osId` vem de
// `useParams()`, como nas abas do próprio módulo `os`.
import { useState } from "react";
import { useNavigate, useParams } from "react-router";
import { useMutation, useQuery } from "@tanstack/react-query";
import { ShieldTick } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { GarantiaCard } from "@/components/features/garantia/garantia-card";
import { VoidModal } from "@/components/features/garantia/void-modal";
import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { errorMessage } from "@/lib/api";
import type { GarantiaItem } from "@/lib/api/garantia";
import { garantiaApi, garantiaKeys } from "@/lib/api/garantia";
import { osApi } from "@/lib/api/os";
import { useAuth } from "@/lib/auth";
import { notify } from "@/lib/notify";

export function WarrantyTab() {
    const { id = "" } = useParams();
    const { tenant } = useAuth();
    const navigate = useNavigate();
    const [emAnulacao, setEmAnulacao] = useState<GarantiaItem | null>(null);

    const consulta = useQuery({
        queryKey: garantiaKeys.os(tenant?.id, id),
        queryFn: () => garantiaApi.porOs(id),
        enabled: !!id,
    });

    // A abertura do retorno é do módulo `os`: ele valida as garantias e devolve a URL do wizard.
    const abrirRetorno = useMutation({
        mutationFn: (garantia: GarantiaItem) => osApi.abrirGarantia(garantia.osId, [garantia.id]),
        onSuccess: (resposta) => navigate(resposta.wizardUrl),
        onError: (e) => notify.warning("Não deu para abrir o retorno", errorMessage(e)),
    });

    if (consulta.isError) {
        return <ErrorState error={consulta.error} onRetry={() => consulta.refetch()} isRetrying={consulta.isFetching} />;
    }

    if (consulta.isLoading || !consulta.data) {
        return <SkeletonList count={2} variant="card" />;
    }

    const { daOs, doVeiculo, garantiaDeOsNumero, garantiaDeOsId, entregue } = consulta.data;
    const temAlgo = daOs.length > 0 || doVeiculo.length > 0;

    return (
        <div className="flex flex-col gap-5">
            {garantiaDeOsId && (
                <div className="flex flex-col gap-2 rounded-xl bg-warning-primary p-4 sm:flex-row sm:items-center sm:justify-between">
                    <p className="text-sm text-warning-primary">
                        Esta OS é um <strong>retorno em garantia</strong>
                        {garantiaDeOsNumero ? ` da OS #${garantiaDeOsNumero}` : ""}. Os itens cobertos vão sem custo e contam como retrabalho.
                    </p>
                    <Button size="sm" color="secondary" className="min-h-11 sm:shrink-0" onClick={() => navigate(`/os/${garantiaDeOsId}`)}>
                        Ver a OS original
                    </Button>
                </div>
            )}

            <section className="flex flex-col gap-3">
                <div className="flex items-baseline justify-between gap-2">
                    <h3 className="text-md font-semibold text-primary">Garantias desta OS</h3>
                    {!entregue && <span className="text-xs text-tertiary">Geradas na entrega</span>}
                </div>

                {daOs.length === 0 ? (
                    <p className="rounded-xl bg-secondary p-4 text-sm text-secondary">
                        {entregue
                            ? "Nenhum item desta OS gerou garantia. Taxas e descontos não geram, e um item pode estar com prazo e km zerados no catálogo."
                            : "As garantias são criadas quando o veículo é entregue. A tela de entrega mostra antes quais serão."}
                    </p>
                ) : (
                    <div className="flex flex-col gap-3">
                        {daOs.map((garantia) => (
                            <GarantiaCard
                                key={garantia.id}
                                garantia={garantia}
                                mostrarVeiculo={false}
                                onAcionar={(g) => abrirRetorno.mutate(g)}
                                onAnular={setEmAnulacao}
                            />
                        ))}
                    </div>
                )}
            </section>

            {doVeiculo.length > 0 && (
                <section className="flex flex-col gap-3">
                    <h3 className="text-md font-semibold text-primary">Outras garantias vigentes do veículo</h3>
                    <div className="flex flex-col gap-3">
                        {doVeiculo.map((garantia) => (
                            <GarantiaCard
                                key={garantia.id}
                                garantia={garantia}
                                onAcionar={(g) => abrirRetorno.mutate(g)}
                                onAbrirOs={(g) => navigate(`/os/${g.osId}`)}
                            />
                        ))}
                    </div>
                </section>
            )}

            {!temAlgo && entregue && (
                <EmptyState
                    compact
                    icon={ShieldTick}
                    title="Sem garantia registrada"
                    description="Nada nesta OS e nada no histórico do veículo. A garantia nasce de item aprovado e executado na entrega."
                />
            )}

            <VoidModal garantia={emAnulacao} isOpen={!!emAnulacao} onClose={() => setEmAnulacao(null)} />
        </div>
    );
}
