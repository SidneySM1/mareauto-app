// /pesquisas · Satisfação · Dono, Gerente, Recepção, Comercial (TELAS §3.23; API §19; SAT-01b).
//
// Duas perguntas respondidas aqui, nesta ordem: "como estamos?" (NPS, média e taxa de resposta do
// período, no KpiStrip) e "quem precisa de um telefonema hoje?" (notas ≤ 6 sem retorno, em destaque).
// O resto é a lista de respostas com o comentário por inteiro, que é a parte que a oficina lê.
//
// Período em chips olhando para trás (o DateChips da fundação só olha para frente), filtro de mecânico
// alimentado pela PRÓPRIA resposta da API — nada de depender do módulo equipe para montar o Select.
import { useEffect, useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Star01, ThumbsUp } from "@untitledui/icons";
import { PaginationCardAdvanced } from "@/components/application/pagination/pagination";
import { Select } from "@/components/base/select/select";
import { RespostaCard } from "@/components/features/pesquisa/resposta-card";
import { RetornoModal } from "@/components/features/pesquisa/retorno-modal";
import { ChipGroup } from "@/components/shared/chip-group";
import { EmptyState, NoResults } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { FilterBar } from "@/components/shared/filter-bar";
import { KpiStrip, type KpiItem } from "@/components/shared/kpi-strip";
import { SkeletonList } from "@/components/shared/skeleton-list";
import type { PesquisaItem } from "@/lib/api/pesquisas";
import { pesquisasApi, pesquisasKeys } from "@/lib/api/pesquisas";
import { useAuth } from "@/lib/auth";
import {
    formatMediaNota,
    formatNps,
    formatTaxaDeResposta,
    NOTA_DETRATOR,
    PERIODOS_PESQUISA,
    type PeriodoPesquisa,
    periodoParaDatas,
} from "@/lib/labels/pesquisa";
import { keepWithin } from "@/lib/query";

const TAMANHO_PAGINA = 20;
const TODOS_MECANICOS = "todos";

export default function PesquisasPage() {
    const { tenant } = useAuth();
    const tenantId = tenant?.id ?? null;
    const timezone = tenant?.timezone;

    const [periodo, setPeriodo] = useState<PeriodoPesquisa>("90");
    const [mecanicoId, setMecanicoId] = useState<string>(TODOS_MECANICOS);
    const [soNotasBaixas, setSoNotasBaixas] = useState(false);
    const [pagina, setPagina] = useState(1);
    const [emRetorno, setEmRetorno] = useState<PesquisaItem | null>(null);

    const datas = useMemo(() => periodoParaDatas(periodo), [periodo]);

    const filtro = useMemo(
        () => ({
            de: datas.de,
            ate: datas.ate,
            mecanicoId: mecanicoId === TODOS_MECANICOS ? null : mecanicoId,
            notaMax: soNotasBaixas ? NOTA_DETRATOR : null,
        }),
        [datas.de, datas.ate, mecanicoId, soNotasBaixas],
    );

    // Trocar filtro volta para a primeira página (senão a página 3 de um filtro novo vem vazia).
    useEffect(() => setPagina(1), [filtro]);

    const lista = useQuery({
        queryKey: pesquisasKeys.lista(tenantId, { ...filtro, page: pagina, pageSize: TAMANHO_PAGINA }),
        queryFn: () => pesquisasApi.listar({ ...filtro, page: pagina, pageSize: TAMANHO_PAGINA }),
        placeholderData: keepWithin(tenantId),
    });

    const itens = lista.data?.items ?? [];
    const resumo = lista.data?.resumo;
    const total = lista.data?.total ?? 0;
    const totalPaginas = Math.max(1, Math.ceil(total / TAMANHO_PAGINA));
    const temFiltro = soNotasBaixas || mecanicoId !== TODOS_MECANICOS || periodo !== "tudo";

    const kpis: KpiItem[] = [
        {
            key: "nps",
            label: "NPS do período",
            value: formatNps(resumo?.nps),
            hint: resumo ? `${resumo.promotores} promotores · ${resumo.detratores} detratores` : undefined,
            icon: ThumbsUp,
            tone: npsTone(resumo?.nps),
        },
        {
            key: "media",
            label: "Nota média",
            value: formatMediaNota(resumo?.media),
            hint: resumo ? `${resumo.respostas} ${resumo.respostas === 1 ? "resposta" : "respostas"}` : undefined,
            icon: Star01,
            tone: "brand",
        },
        {
            key: "taxa",
            label: "Responderam",
            value: formatTaxaDeResposta(resumo?.taxaDeResposta),
            hint: resumo ? `de ${resumo.enviadas} ${resumo.enviadas === 1 ? "convite" : "convites"}` : undefined,
        },
        {
            key: "retornos",
            label: "Retornos pendentes",
            value: resumo?.retornosPendentes ?? 0,
            hint: resumo?.retornosPendentes ? "Nota ≤ 6 sem contato" : "Nada em aberto",
            tone: resumo?.retornosPendentes ? "error" : "success",
            onClick: resumo?.retornosPendentes ? () => setSoNotasBaixas(true) : undefined,
        },
    ];

    const opcoesDeMecanico = [
        { id: TODOS_MECANICOS, label: "Todos os mecânicos" },
        ...(lista.data?.mecanicos ?? []).map((m) => ({
            id: m.id,
            label: m.nome,
            supportingText: `NPS ${formatNps(m.nps)} · ${m.respostas} ${m.respostas === 1 ? "resposta" : "respostas"}`,
        })),
    ];

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-col gap-1">
                <h1 className="text-display-xs font-semibold text-primary">Satisfação</h1>
                <p className="text-md text-tertiary">O que os clientes responderam depois da entrega, e quem ainda precisa de um retorno.</p>
            </header>

            <KpiStrip items={kpis} isLoading={lista.isPending} columns={4} />

            <FilterBar
                aria-label="Período das respostas"
                options={PERIODOS_PESQUISA.map((p) => ({ id: p.id, label: p.label }))}
                value={periodo}
                onChange={(id) => setPeriodo(id as PeriodoPesquisa)}
            >
                <div className="flex flex-col gap-3 sm:flex-row sm:items-end">
                    <Select
                        label="Mecânico"
                        hideLabel
                        size="sm"
                        options={opcoesDeMecanico}
                        value={mecanicoId}
                        onChange={setMecanicoId}
                        placeholder="Todos os mecânicos"
                        className="sm:w-56"
                    />
                    {/* Atalho para o trabalho do dia; é o mesmo filtro do KPI "Retornos pendentes". */}
                    <ChipGroup
                        aria-label="Somente notas baixas"
                        size="sm"
                        allowEmpty={false}
                        options={[
                            { id: "todas", label: "Todas" },
                            { id: "baixas", label: `Notas ≤ ${NOTA_DETRATOR}` },
                        ]}
                        value={soNotasBaixas ? "baixas" : "todas"}
                        onChange={(id) => setSoNotasBaixas(id === "baixas")}
                    />
                </div>
            </FilterBar>

            {lista.isPending && <SkeletonList count={4} variant="card" />}

            {lista.isError && <ErrorState error={lista.error} onRetry={() => lista.refetch()} />}

            {lista.isSuccess && itens.length === 0 && temFiltro && (
                <NoResults
                    description="Nenhuma resposta no período com estes filtros."
                    onClear={() => {
                        setPeriodo("tudo");
                        setMecanicoId(TODOS_MECANICOS);
                        setSoNotasBaixas(false);
                    }}
                />
            )}

            {lista.isSuccess && itens.length === 0 && !temFiltro && (
                <EmptyState
                    icon={Star01}
                    title="Nenhuma pesquisa respondida ainda"
                    description="A pesquisa sai sozinha no WhatsApp um dia depois de cada entrega. As respostas aparecem aqui com a nota, o comentário e o NPS do período."
                />
            )}

            {itens.length > 0 && (
                <div className="flex flex-col gap-4">
                    <p className="text-sm text-tertiary" aria-live="polite">
                        {total === 1 ? "1 pesquisa" : `${total.toLocaleString("pt-BR")} pesquisas`}
                        {lista.isFetching && " · atualizando…"}
                    </p>

                    <div className="flex flex-col gap-3">
                        {itens.map((item) => (
                            <RespostaCard key={item.id} item={item} timezone={timezone} onRegistrarRetorno={setEmRetorno} />
                        ))}
                    </div>

                    {totalPaginas > 1 && <PaginationCardAdvanced page={pagina} total={totalPaginas} onPageChange={setPagina} />}
                </div>
            )}

            <RetornoModal pesquisa={emRetorno} isOpen={!!emRetorno} onClose={() => setEmRetorno(null)} />
        </div>
    );
}

/** Cor do KPI de NPS: positivo é bom, zero a −1 é alerta, negativo é problema. */
function npsTone(nps: number | null | undefined): KpiItem["tone"] {
    if (nps === null || nps === undefined) return "default";
    if (nps >= 50) return "success";
    if (nps >= 0) return "brand";
    return "error";
}
