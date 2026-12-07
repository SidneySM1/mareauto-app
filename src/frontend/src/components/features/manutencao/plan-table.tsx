// Tabela do plano preventivo do veículo (TELAS §3.17, aba "Plano preventivo"): item × intervalo ×
// última × próxima × status, com chip de severidade. É a leitura humana do que o Radar usa para
// dizer "está na hora de trocar o óleo" e "não temos registro de troca da correia".
//
// Importado por OUTROS módulos (ficha do veículo, Configurações): busca os dados sozinho a partir do
// `veiculoId`, com skeleton, erro e vazio próprios. Desktop: tabela; abaixo de md: cards.
import { useMemo, useState } from "react";
import { AlertTriangle, Calendar, CheckDone01, HelpCircle, Plus, RefreshCw01, Settings01 } from "@untitledui/icons";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { DeclareRecordSheet } from "@/components/features/manutencao/declare-record-sheet";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { ChipGroup } from "@/components/shared/chip-group";
import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { errorMessage } from "@/lib/api";
import { type ItemDoPlano, type PlanoDoVeiculo, manutencaoApi, manutencaoKeys } from "@/lib/api/manutencao";
import type { PlanStatus } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { kmPorSemana } from "@/lib/labels/base";
import {
    MAINTENANCE_CRITICALITY_COLORS,
    PLAN_STATUS_COLORS,
    PLAN_STATUS_ORDER,
    faltaLabel,
    intervaloLabel,
} from "@/lib/labels/manutencao";
import { notify } from "@/lib/notify";
import { cx } from "@/utils/cx";

export interface PlanTableProps {
    veiculoId: string;
    /** Km atual do veículo (pré-preenche o registro declarado). */
    kmAtual?: number | null;
    /** Esconde o cabeçalho com a projeção de km e as ações (quando a tela já tem os seus). */
    hideHeader?: boolean;
    /** Chamado quando o plano muda (registro novo, intervalo ajustado, recálculo). */
    onChange?: (plano: PlanoDoVeiculo) => void;
    className?: string;
}

const FILTROS: { id: "atencao" | "todos"; label: string }[] = [
    { id: "atencao", label: "Precisa de atenção" },
    { id: "todos", label: "Todos os itens" },
];

const ICONE_STATUS: Record<PlanStatus, typeof CheckDone01> = {
    Ok: CheckDone01,
    DueSoon: Calendar,
    Overdue: AlertTriangle,
    NoRecord: HelpCircle,
};

function dataBr(iso: string | null | undefined): string {
    if (!iso) return "—";
    const [ano, mes, dia] = iso.slice(0, 10).split("-");
    return `${dia}/${mes}/${ano}`;
}

function kmBr(km: number | null | undefined): string {
    return km === null || km === undefined ? "—" : `${km.toLocaleString("pt-BR")} km`;
}

export function PlanTable({ veiculoId, kmAtual, hideHeader, onChange, className }: PlanTableProps) {
    const { tenant, can } = useAuth();
    const queryClient = useQueryClient();

    const [filtro, setFiltro] = useState<"atencao" | "todos">("atencao");
    const [declarar, setDeclarar] = useState<{ open: boolean; tipoIds?: string[] }>({ open: false });
    const [ajustando, setAjustando] = useState<ItemDoPlano | null>(null);

    const podeEditar = can("manutencao.editar_intervalos");
    const podeDeclarar = can("manutencao.registrar_declarado");

    const query = useQuery<PlanoDoVeiculo>({
        queryKey: manutencaoKeys.plano(tenant?.id, veiculoId),
        queryFn: () => manutencaoApi.plano(veiculoId),
        enabled: !!veiculoId,
    });

    const recalcular = useMutation({
        mutationFn: () => manutencaoApi.recalcular(veiculoId),
        onSuccess: async () => {
            notify.success("Plano recalculado", "Status e próximos vencimentos atualizados.");
            await queryClient.invalidateQueries({ queryKey: manutencaoKeys.plano(tenant?.id, veiculoId) });
        },
        onError: (error) => notify.warning("Não deu para recalcular", errorMessage(error)),
    });

    const itens = query.data?.itens ?? [];
    const precisamAtencao = useMemo(() => itens.filter((i) => i.status !== "Ok"), [itens]);
    const visiveis = useMemo(() => {
        const base = filtro === "atencao" && precisamAtencao.length > 0 ? precisamAtencao : itens;
        return [...base].sort((a, b) => PLAN_STATUS_ORDER[a.status] - PLAN_STATUS_ORDER[b.status] || a.nome.localeCompare(b.nome, "pt-BR"));
    }, [filtro, itens, precisamAtencao]);

    if (query.isLoading) return <SkeletonList count={5} variant="row" className={className} />;

    if (query.isError) {
        return <ErrorState error={query.error} onRetry={() => query.refetch()} isRetrying={query.isFetching} compact className={className} />;
    }

    if (itens.length === 0) {
        return (
            <div className={className}>
                <EmptyState
                    compact
                    title="Nenhum item de manutenção ativo"
                    description="Ligue os itens em Configurações › Manutenção para o plano deste veículo aparecer aqui."
                    action={podeEditar ? { label: "Abrir Configurações › Manutenção", href: "/configuracoes?aba=manutencao", icon: Settings01 } : undefined}
                />
            </div>
        );
    }

    return (
        <div className={cx("flex flex-col gap-4", className)}>
            {!hideHeader && (
                <div className="flex flex-col gap-3 md:flex-row md:items-end md:justify-between">
                    <div className="min-w-0">
                        <p className="text-sm text-tertiary">
                            Km estimado para hoje: <span className="font-semibold text-primary">{kmBr(query.data?.kmProjetado)}</span>
                        </p>
                        {/* Por SEMANA, e não por dia: ninguém diz "rodo 42 km por dia", diz "uns
                            300 por semana". O cálculo continua em km/dia, que é a unidade do
                            intervalo; só a leitura muda. */}
                        <p className="text-xs text-quaternary">
                            {query.data?.mediaEstimada
                                ? `Sem histórico para medir: usando ${kmPorSemana(query.data?.mediaDiariaKm)} km por semana.`
                                : `Média medida: ${kmPorSemana(query.data?.mediaDiariaKm)} km por semana desde ${dataBr(query.data?.kmBaseEm)}.`}
                        </p>
                    </div>
                    <div className="flex flex-wrap gap-2">
                        {podeDeclarar && (
                            <Button size="md" color="secondary" className="min-h-11" iconLeading={Plus} onClick={() => setDeclarar({ open: true })}>
                                Registrar feito fora
                            </Button>
                        )}
                        <Button
                            size="md"
                            color="tertiary"
                            className="min-h-11"
                            iconLeading={RefreshCw01}
                            isLoading={recalcular.isPending}
                            onClick={() => recalcular.mutate()}
                        >
                            Recalcular
                        </Button>
                    </div>
                </div>
            )}

            {precisamAtencao.length > 0 && (
                <ChipGroup
                    aria-label="Filtrar itens do plano"
                    size="sm"
                    allowEmpty={false}
                    options={FILTROS.map((f) => ({
                        id: f.id,
                        label: f.id === "atencao" ? `${f.label} (${precisamAtencao.length})` : `${f.label} (${itens.length})`,
                    }))}
                    value={filtro}
                    onChange={(valor) => setFiltro(valor === "todos" ? "todos" : "atencao")}
                />
            )}

            {/* Desktop: tabela. */}
            <div className="hidden overflow-x-auto rounded-xl ring-1 ring-secondary md:block">
                <table className="w-full min-w-3xl border-collapse text-left">
                    <thead className="bg-secondary">
                        <tr className="text-xs font-semibold text-quaternary uppercase">
                            <th scope="col" className="px-4 py-3">Item</th>
                            <th scope="col" className="px-4 py-3">Intervalo</th>
                            <th scope="col" className="px-4 py-3">Última</th>
                            <th scope="col" className="px-4 py-3">Próxima</th>
                            <th scope="col" className="px-4 py-3">Situação</th>
                            {podeEditar && <th scope="col" className="px-4 py-3 text-right">Ajustar</th>}
                        </tr>
                    </thead>
                    <tbody className="divide-y divide-secondary">
                        {visiveis.map((item) => {
                            const Icone = ICONE_STATUS[item.status];
                            return (
                                <tr key={item.tipoId} className="align-top">
                                    <td className="px-4 py-3">
                                        <div className="flex flex-col gap-1">
                                            <span className="text-sm font-medium text-primary">{item.nome}</span>
                                            <span>
                                                <Badge size="sm" color={MAINTENANCE_CRITICALITY_COLORS[item.criticidade]}>
                                                    {item.criticidadeRotulo}
                                                </Badge>
                                            </span>
                                        </div>
                                    </td>
                                    <td className="px-4 py-3 text-sm text-tertiary">
                                        {intervaloLabel(item.intervaloKm, item.intervaloMeses)}
                                        {item.intervaloSobrescrito && <span className="block text-xs text-brand-secondary">ajustado para este veículo</span>}
                                    </td>
                                    <td className="px-4 py-3 text-sm text-tertiary">
                                        {item.ultimaEm || item.ultimaKm !== null ? (
                                            <>
                                                <span className="block text-primary">{dataBr(item.ultimaEm)}</span>
                                                <span className="block text-xs">
                                                    {kmBr(item.ultimaKm)} · {item.ultimaOrigemRotulo}
                                                </span>
                                            </>
                                        ) : (
                                            "Sem registro"
                                        )}
                                    </td>
                                    <td className="px-4 py-3 text-sm text-tertiary">
                                        {item.proximoEm || item.proximoKm !== null ? (
                                            <>
                                                <span className="block text-primary">{item.proximoKm !== null ? kmBr(item.proximoKm) : dataBr(item.proximoEm)}</span>
                                                <span className="block text-xs">
                                                    {item.proximoKm !== null && item.proximoEm ? `ou ${dataBr(item.proximoEm)}` : (faltaLabel(item.faltamKm, item.faltamDias) ?? "")}
                                                </span>
                                            </>
                                        ) : (
                                            "—"
                                        )}
                                    </td>
                                    <td className="px-4 py-3">
                                        <div className="flex flex-col gap-1">
                                            <span className="flex items-center gap-1.5">
                                                <Icone className="size-4 text-fg-quaternary" aria-hidden="true" />
                                                <Badge size="sm" color={PLAN_STATUS_COLORS[item.status]}>
                                                    {item.statusRotulo}
                                                </Badge>
                                            </span>
                                            {item.adiadoAte && <span className="text-xs text-tertiary">adiado até {dataBr(item.adiadoAte)}</span>}
                                            {!item.adiadoAte && item.status !== "NoRecord" && (
                                                <span className="text-xs text-tertiary">{faltaLabel(item.faltamKm, item.faltamDias)}</span>
                                            )}
                                        </div>
                                    </td>
                                    {podeEditar && (
                                        <td className="px-4 py-3 text-right">
                                            <Button size="sm" color="link-gray" onClick={() => setAjustando(item)}>
                                                Intervalo
                                            </Button>
                                        </td>
                                    )}
                                </tr>
                            );
                        })}
                    </tbody>
                </table>
            </div>

            {/* Mobile: um card por item (390 px). */}
            <ul className="flex flex-col gap-3 md:hidden">
                {visiveis.map((item) => (
                    <li key={item.tipoId} className="flex flex-col gap-2 rounded-xl bg-primary p-4 ring-1 ring-secondary">
                        <div className="flex items-start justify-between gap-2">
                            <span className="text-sm font-semibold text-primary">{item.nome}</span>
                            <Badge size="sm" color={PLAN_STATUS_COLORS[item.status]}>
                                {item.statusRotulo}
                            </Badge>
                        </div>
                        <div className="flex flex-wrap items-center gap-2">
                            <Badge size="sm" color={MAINTENANCE_CRITICALITY_COLORS[item.criticidade]}>
                                {item.criticidadeRotulo}
                            </Badge>
                            <span className="text-xs text-tertiary">{intervaloLabel(item.intervaloKm, item.intervaloMeses)}</span>
                        </div>
                        <dl className="grid grid-cols-2 gap-2 text-xs">
                            <div>
                                <dt className="text-quaternary">Última</dt>
                                <dd className="text-secondary">
                                    {item.ultimaEm || item.ultimaKm !== null ? `${dataBr(item.ultimaEm)} · ${kmBr(item.ultimaKm)}` : "Sem registro"}
                                </dd>
                            </div>
                            <div>
                                <dt className="text-quaternary">Próxima</dt>
                                <dd className="text-secondary">
                                    {item.proximoKm !== null ? kmBr(item.proximoKm) : dataBr(item.proximoEm)}
                                </dd>
                            </div>
                        </dl>
                        {item.adiadoAte ? (
                            <p className="text-xs text-tertiary">Adiado até {dataBr(item.adiadoAte)}.</p>
                        ) : (
                            item.status !== "NoRecord" && <p className="text-xs text-tertiary">{faltaLabel(item.faltamKm, item.faltamDias)}</p>
                        )}
                        <div className="flex flex-wrap gap-2 pt-1">
                            {podeDeclarar && (
                                <Button size="sm" color="secondary" className="min-h-11 flex-1" onClick={() => setDeclarar({ open: true, tipoIds: [item.tipoId] })}>
                                    Já fez fora
                                </Button>
                            )}
                            {podeEditar && (
                                <Button size="sm" color="tertiary" className="min-h-11 flex-1" onClick={() => setAjustando(item)}>
                                    Intervalo
                                </Button>
                            )}
                        </div>
                    </li>
                ))}
            </ul>

            <DeclareRecordSheet
                open={declarar.open}
                onClose={() => setDeclarar({ open: false })}
                veiculoId={veiculoId}
                tipoIdsIniciais={declarar.tipoIds}
                kmAtual={kmAtual ?? query.data?.kmBase ?? null}
                onSaved={(r) => onChange?.({ ...(query.data as PlanoDoVeiculo), itens: r.itens, kmProjetado: r.kmProjetado })}
            />

            {ajustando && (
                <AjustarIntervaloSheet
                    item={ajustando}
                    veiculoId={veiculoId}
                    onClose={() => setAjustando(null)}
                    onSaved={(plano) => {
                        setAjustando(null);
                        onChange?.(plano);
                    }}
                />
            )}
        </div>
    );
}

interface AjustarIntervaloSheetProps {
    item: ItemDoPlano;
    veiculoId: string;
    onClose: () => void;
    onSaved: (plano: PlanoDoVeiculo) => void;
}

/**
 * Override de intervalo deste veículo (MAN-02: o plano por veículo é o único lugar de ajuste da
 * oficina) e adiamento do item. Deixar em branco volta a herdar o intervalo do tipo.
 */
function AjustarIntervaloSheet({ item, veiculoId, onClose, onSaved }: AjustarIntervaloSheetProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();

    const [km, setKm] = useState(item.intervaloSobrescrito && item.intervaloKm ? String(item.intervaloKm) : "");
    const [meses, setMeses] = useState(item.intervaloSobrescrito && item.intervaloMeses ? String(item.intervaloMeses) : "");
    const [adiarAte, setAdiarAte] = useState(item.adiadoAte?.slice(0, 10) ?? "");
    const [erroCampos, setErroCampos] = useState<Record<string, string>>({});
    const [erro, setErro] = useState<string | null>(null);

    const salvar = useMutation({
        mutationFn: (herdar: boolean) =>
            manutencaoApi.ajustarPlano(veiculoId, item.tipoId, {
                herdarDoTipo: herdar,
                intervaloKm: herdar ? undefined : km.trim() ? Number(km) : 0,
                intervaloMeses: herdar ? undefined : meses.trim() ? Number(meses) : 0,
                adiarAte: adiarAte.trim() || null,
            }),
        onSuccess: async (plano) => {
            notify.success("Intervalo atualizado", `${item.nome} recalculado para este veículo.`);
            await queryClient.invalidateQueries({ queryKey: manutencaoKeys.plano(tenant?.id, veiculoId) });
            onSaved(plano);
        },
        onError: (error) => {
            setErro(errorMessage(error, "Não deu para salvar o intervalo."));
            setErroCampos({});
        },
    });

    return (
        <BottomSheet
            open
            onClose={onClose}
            title={`Intervalo de ${item.nome}`}
            description="Vale só para este veículo. Em branco volta a usar o intervalo padrão da oficina."
            isDismissable={!salvar.isPending}
            footer={
                <div className="flex flex-col gap-2 sm:flex-row sm:justify-between">
                    <Button color="link-gray" size="lg" className="min-h-11" onClick={() => salvar.mutate(true)} isDisabled={salvar.isPending}>
                        Usar o padrão da oficina
                    </Button>
                    <div className="flex flex-col gap-2 sm:flex-row">
                        <Button color="secondary" size="lg" className="min-h-11" onClick={onClose} isDisabled={salvar.isPending}>
                            Cancelar
                        </Button>
                        <Button size="lg" className="min-h-11" isLoading={salvar.isPending} showTextWhileLoading onClick={() => salvar.mutate(false)}>
                            Salvar
                        </Button>
                    </div>
                </div>
            }
        >
            <div className="flex flex-col gap-5 px-4 pb-4 sm:px-6">
                <p className="text-sm text-tertiary">
                    Padrão da oficina: <span className="font-medium text-secondary">{intervaloLabel(item.intervaloKm, item.intervaloMeses)}</span>
                </p>
                <div className="grid gap-4 sm:grid-cols-2">
                    <Input
                        label="A cada (km)"
                        inputMode="numeric"
                        size="md"
                        placeholder="Ex.: 5000"
                        value={km}
                        onChange={(v) => setKm(v.replace(/\D/g, ""))}
                        isInvalid={!!erroCampos.intervaloKm}
                        hint={erroCampos.intervaloKm ?? "Em branco: não vence por km."}
                    />
                    <Input
                        label="A cada (meses)"
                        inputMode="numeric"
                        size="md"
                        placeholder="Ex.: 6"
                        value={meses}
                        onChange={(v) => setMeses(v.replace(/\D/g, ""))}
                        isInvalid={!!erroCampos.intervaloMeses}
                        hint={erroCampos.intervaloMeses ?? "Em branco: não vence por tempo."}
                    />
                </div>
                <Input
                    label="Adiar o aviso até"
                    type="date"
                    size="md"
                    value={adiarAte}
                    onChange={setAdiarAte}
                    isInvalid={!!erroCampos.adiarAte}
                    hint={erroCampos.adiarAte ?? "Enquanto durar, o item não entra na fila do Radar."}
                />
                {erro && (
                    <p role="alert" className="text-sm font-medium text-error-primary">
                        {erro}
                    </p>
                )}
            </div>
        </BottomSheet>
    );
}

export default PlanTable;
