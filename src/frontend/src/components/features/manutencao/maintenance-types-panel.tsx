// Conteúdo da aba "Manutenção" das Configurações (TELAS §3.29): os intervalos padrão da oficina
// (os 23 itens de DOMINIO §6 mais o que ela criou), com ativar/desativar e "Restaurar padrão".
//
// Mora aqui, em features/manutencao, porque a página /configuracoes é do módulo `configuracoes`:
// ele importa este painel e o renderiza na aba. Os alertas de regra do Radar
// (`GET /api/radar/regras/alertas`) são do módulo `radar` e entram ao lado deste painel.
import { useState } from "react";
import { RefreshCw01 } from "@untitledui/icons";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Toggle } from "@/components/base/toggle/toggle";
import { ErrorState } from "@/components/shared/error-state";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { errorMessage } from "@/lib/api";
import { type AtualizarTipoBody, type TipoManutencao, manutencaoApi, manutencaoKeys } from "@/lib/api/manutencao";
import { useAuth } from "@/lib/auth";
import { MAINTENANCE_CRITICALITY_COLORS, intervaloLabel } from "@/lib/labels/manutencao";
import { notify } from "@/lib/notify";
import { cx } from "@/utils/cx";

export interface MaintenanceTypesPanelProps {
    className?: string;
}

export function MaintenanceTypesPanel({ className }: MaintenanceTypesPanelProps) {
    const { tenant, can } = useAuth();
    const queryClient = useQueryClient();
    const podeEditar = can("manutencao.editar_intervalos");

    const query = useQuery<TipoManutencao[]>({
        queryKey: manutencaoKeys.tipos(tenant?.id),
        queryFn: () => manutencaoApi.tipos(),
    });

    const invalidar = () => queryClient.invalidateQueries({ queryKey: ["manutencao", tenant?.id ?? null] });

    const atualizar = useMutation({
        mutationFn: ({ id, body }: { id: string; body: AtualizarTipoBody }) => manutencaoApi.atualizarTipo(id, body),
        onSuccess: async (tipo) => {
            notify.success(`${tipo.nome} atualizado`, intervaloLabel(tipo.intervaloKm, tipo.intervaloMeses));
            await invalidar();
        },
        onError: (error) => notify.warning("Não deu para salvar", errorMessage(error)),
    });

    const restaurar = useMutation({
        mutationFn: () => manutencaoApi.restaurarPadrao(),
        onSuccess: async (r) => {
            notify.success(
                r.criados === 0 ? "Nada a restaurar" : `${r.criados} item(ns) recriado(s)`,
                r.criados === 0 ? "Todos os itens padrão já existem." : "Os intervalos que você ajustou foram mantidos.",
            );
            await invalidar();
        },
        onError: (error) => notify.warning("Não deu para restaurar", errorMessage(error)),
    });

    if (query.isLoading) return <SkeletonList count={6} variant="row" className={className} />;
    if (query.isError) return <ErrorState error={query.error} onRetry={() => query.refetch()} isRetrying={query.isFetching} compact className={className} />;

    const tipos = query.data ?? [];

    return (
        <section className={cx("flex flex-col gap-4", className)}>
            <header className="flex flex-col gap-3 md:flex-row md:items-end md:justify-between">
                <div className="min-w-0">
                    <h2 className="text-lg font-semibold text-primary">Intervalos de manutenção</h2>
                    <p className="text-sm text-tertiary">
                        Valem para todos os veículos. Para mudar só um carro, ajuste na aba "Plano preventivo" da ficha dele.
                    </p>
                </div>
                {podeEditar && (
                    <Button
                        size="md"
                        color="secondary"
                        className="min-h-11"
                        iconLeading={RefreshCw01}
                        isLoading={restaurar.isPending}
                        onClick={() => restaurar.mutate()}
                    >
                        Restaurar padrão
                    </Button>
                )}
            </header>

            <ul className="flex flex-col gap-3">
                {tipos.map((tipo) => (
                    <TipoLinha
                        key={tipo.id}
                        tipo={tipo}
                        podeEditar={podeEditar}
                        isSaving={atualizar.isPending && atualizar.variables?.id === tipo.id}
                        onSalvar={(body) => atualizar.mutate({ id: tipo.id, body })}
                    />
                ))}
            </ul>
        </section>
    );
}

interface TipoLinhaProps {
    tipo: TipoManutencao;
    podeEditar: boolean;
    isSaving: boolean;
    onSalvar: (body: AtualizarTipoBody) => void;
}

function TipoLinha({ tipo, podeEditar, isSaving, onSalvar }: TipoLinhaProps) {
    const [km, setKm] = useState(tipo.intervaloKm ? String(tipo.intervaloKm) : "");
    const [meses, setMeses] = useState(tipo.intervaloMeses ? String(tipo.intervaloMeses) : "");

    const mudou = (Number(km) || 0) !== (tipo.intervaloKm ?? 0) || (Number(meses) || 0) !== (tipo.intervaloMeses ?? 0);

    return (
        <li className={cx("flex flex-col gap-3 rounded-xl bg-primary p-4 ring-1 ring-secondary", !tipo.ativo && "opacity-60")}>
            <div className="flex flex-wrap items-start justify-between gap-2">
                <div className="min-w-0">
                    <p className="text-sm font-semibold text-primary">{tipo.nome}</p>
                    <p className="text-xs text-tertiary">{intervaloLabel(tipo.intervaloKm, tipo.intervaloMeses)}</p>
                </div>
                <div className="flex flex-wrap items-center gap-2">
                    <Badge size="sm" color={MAINTENANCE_CRITICALITY_COLORS[tipo.criticidade]}>
                        {tipo.criticidadeRotulo}
                    </Badge>
                    {tipo.exigeCorreiaDentada && (
                        <Badge size="sm" color="gray">
                            só com correia dentada
                        </Badge>
                    )}
                    {tipo.combustiveis && tipo.combustiveis.length > 0 && (
                        <Badge size="sm" color="gray">
                            {tipo.combustiveis.length} combustíveis
                        </Badge>
                    )}
                </div>
            </div>

            {podeEditar && (
                <div className="flex flex-col gap-3 sm:flex-row sm:items-end">
                    <Input
                        label="A cada (km)"
                        inputMode="numeric"
                        size="sm"
                        placeholder="—"
                        value={km}
                        onChange={(v) => setKm(v.replace(/\D/g, ""))}
                        className="sm:max-w-40"
                    />
                    <Input
                        label="A cada (meses)"
                        inputMode="numeric"
                        size="sm"
                        placeholder="—"
                        value={meses}
                        onChange={(v) => setMeses(v.replace(/\D/g, ""))}
                        className="sm:max-w-40"
                    />
                    <div className="flex flex-1 flex-wrap items-center justify-between gap-3">
                        <Toggle
                            label="Ativo"
                            isSelected={tipo.ativo}
                            onChange={(ativo) => onSalvar({ ativo })}
                            isDisabled={isSaving}
                            size="sm"
                        />
                        <Button
                            size="sm"
                            className="min-h-11"
                            isDisabled={!mudou || isSaving}
                            isLoading={isSaving}
                            onClick={() =>
                                onSalvar({
                                    intervaloKm: km.trim() ? Number(km) : 0,
                                    intervaloMeses: meses.trim() ? Number(meses) : 0,
                                })
                            }
                        >
                            Salvar
                        </Button>
                    </div>
                </div>
            )}
        </li>
    );
}

export default MaintenanceTypesPanel;
