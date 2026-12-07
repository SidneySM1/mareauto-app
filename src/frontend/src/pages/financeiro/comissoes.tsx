// /financeiro/comissoes · Comissões · Dono, Gerente, Financeiro; Mecânico vê as próprias
// (TELAS §3.20; API §18; FIN-04).
//
// Duas leituras na mesma tela, nesta ordem: o RESUMO POR MECÂNICO (é o que a gerência confere e
// fecha) e o DETALHE ITEM A ITEM (é o que o mecânico confere para entender de onde veio o valor).
// Sem o detalhe, a conversa do fim do mês vira discussão de confiança.
//
// O fechamento só AVANÇA: Pendente → Aprovada → Paga. O botão muda de rótulo conforme o que há para
// fazer, e o servidor recusa pular etapa — "pagar" sem ninguém ter conferido é exatamente o erro que
// esta regra existe para evitar.
import { useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { CheckCircle, Coins01, TrendUp02 } from "@untitledui/icons";
import { PaginationCardDefault } from "@/components/application/pagination/pagination";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Select } from "@/components/base/select/select";
import { AbasDoFinanceiro } from "@/components/features/financeiro/abas";
import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { FilterBar } from "@/components/shared/filter-bar";
import { type KpiItem, KpiStrip } from "@/components/shared/kpi-strip";
import { RoleBadge } from "@/components/shared/role-badge";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { errorMessage } from "@/lib/api";
import { financeiroApi, financeiroKeys } from "@/lib/api/financeiro";
import type { CommissionStatus } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { COMISSAO_STATUS_COLORS, periodoAtual, periodosRecentes, rotuloDoPeriodo } from "@/lib/labels/financeiro";
import { notify } from "@/lib/notify";
import { keepWithin } from "@/lib/query";
import { formatMoney, formatPercent } from "@/utils/money";

const TODOS = "todos";
const POR_PAGINA = 25;

export default function ComissoesPage() {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();

    const [periodo, setPeriodo] = useState(() => periodoAtual());
    const [mecanicoId, setMecanicoId] = useState(TODOS);
    const [pagina, setPagina] = useState(1);

    const periodos = useMemo(() => periodosRecentes(12), []);

    const consulta = useQuery({
        queryKey: financeiroKeys.comissoes(tenant?.id, periodo, mecanicoId === TODOS ? null : mecanicoId),
        queryFn: () => financeiroApi.comissoes(periodo, mecanicoId === TODOS ? null : mecanicoId),
        placeholderData: keepWithin(tenant?.id ?? null),
    });

    const dados = consulta.data;

    const fechar = useMutation({
        mutationFn: (status: CommissionStatus) => financeiroApi.fecharComissoes(periodo, status, mecanicoId === TODOS ? null : mecanicoId),
        onSuccess: (r) => {
            queryClient.invalidateQueries({ queryKey: financeiroKeys.todas(tenant?.id) });
            notify.success(
                r.status === "Paid" ? "Comissões marcadas como pagas" : "Comissões aprovadas",
                `${r.afetadas} ${r.afetadas === 1 ? "linha" : "linhas"} em ${rotuloDoPeriodo(r.periodo)}.`,
            );
        },
        onError: (e) => notify.warning("Não deu para fechar o período", errorMessage(e)),
    });

    const linhas = dados?.items ?? [];
    const totalPaginas = Math.max(1, Math.ceil(linhas.length / POR_PAGINA));
    const daPagina = linhas.slice((pagina - 1) * POR_PAGINA, pagina * POR_PAGINA);

    const kpis: KpiItem[] = [
        { key: "total", label: "Total do período", value: formatMoney(dados?.total ?? 0), icon: Coins01 },
        {
            key: "pendente",
            label: "Pendente",
            value: formatMoney(dados?.pendente ?? 0),
            hint: "Aguardando conferência",
            tone: dados?.pendente ? "warning" : "success",
        },
        { key: "aprovado", label: "Aprovado", value: formatMoney(dados?.aprovado ?? 0), hint: "Conferido, a pagar" },
        { key: "pago", label: "Pago", value: formatMoney(dados?.pago ?? 0), icon: TrendUp02, tone: "success" },
    ];

    // O próximo passo possível: aprovar o que está pendente, ou pagar o que já foi aprovado.
    const proximoPasso: CommissionStatus | null = (dados?.pendente ?? 0) > 0 ? "Approved" : (dados?.aprovado ?? 0) > 0 ? "Paid" : null;

    const opcoesDeMecanico = [
        { id: TODOS, label: "Todos os mecânicos" },
        ...(dados?.porMecanico ?? []).map((m) => ({
            id: m.usuarioId,
            label: m.nome,
            supportingText: `${formatMoney(m.total)} · ${m.itens} ${m.itens === 1 ? "item" : "itens"}`,
        })),
    ];

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-col gap-1">
                <h1 className="text-display-xs font-semibold text-primary">Comissões</h1>
                <p className="text-md text-tertiary">
                    Percentual sobre a mão de obra executada, calculado na entrega. Peça, taxa e serviço de terceiro não entram.
                </p>
            </header>

            <AbasDoFinanceiro atual="comissoes" />

            {dados && !dados.comissaoLigada && (
                <p className="rounded-xl bg-warning-primary p-4 text-sm text-warning-primary">
                    O módulo de <strong>comissão</strong> está desligado: nada novo é calculado. O que está listado abaixo foi lançado enquanto ele esteve
                    ligado. Para voltar a calcular, ligue em Configurações › Módulos.
                </p>
            )}

            {dados?.somenteProprias && (
                <p className="rounded-xl bg-secondary p-3 text-sm text-secondary">Você está vendo as suas comissões. O total da oficina é da gerência.</p>
            )}

            <KpiStrip items={kpis} isLoading={consulta.isPending} columns={4} />

            <FilterBar
                aria-label="Período das comissões"
                options={periodos.slice(0, 6).map((p) => ({ id: p, label: rotuloDoPeriodo(p) }))}
                value={periodos.slice(0, 6).includes(periodo) ? periodo : periodos[0]}
                onChange={(id) => {
                    setPeriodo(id);
                    setPagina(1);
                }}
            >
                <div className="flex flex-col gap-3 sm:flex-row sm:items-end">
                    {!dados?.somenteProprias && (
                        <Select
                            label="Mecânico"
                            hideLabel
                            size="sm"
                            options={opcoesDeMecanico}
                            value={mecanicoId}
                            onChange={(id) => {
                                setMecanicoId(id);
                                setPagina(1);
                            }}
                            placeholder="Todos os mecânicos"
                            className="sm:w-56"
                        />
                    )}

                    {dados?.podeFechar && proximoPasso && (
                        <Button
                            size="sm"
                            className="min-h-11"
                            iconLeading={CheckCircle}
                            isLoading={fechar.isPending}
                            onClick={() => fechar.mutate(proximoPasso)}
                        >
                            {proximoPasso === "Approved" ? "Aprovar pendentes" : "Marcar como pagas"}
                        </Button>
                    )}
                </div>
            </FilterBar>

            {consulta.isError && <ErrorState error={consulta.error} onRetry={() => consulta.refetch()} isRetrying={consulta.isFetching} />}

            {consulta.isPending && <SkeletonList count={4} variant="row" />}

            {dados && linhas.length === 0 && (
                <EmptyState
                    icon={Coins01}
                    title={`Nenhuma comissão em ${rotuloDoPeriodo(periodo)}`}
                    description={
                        dados.comissaoLigada
                            ? "A comissão é calculada quando a OS é entregue, sobre os itens de mão de obra executados. Confira se os mecânicos têm percentual configurado em Equipe."
                            : "O módulo de comissão está desligado neste período."
                    }
                />
            )}

            {dados && dados.porMecanico.length > 0 && (
                <section className="flex flex-col gap-3">
                    <h2 className="text-md font-semibold text-primary">Por mecânico</h2>
                    <ul className="flex flex-col divide-y divide-secondary rounded-xl ring-1 ring-secondary ring-inset">
                        {dados.porMecanico.map((m) => (
                            <li key={m.usuarioId} className="flex flex-col gap-2 p-3 sm:flex-row sm:items-center sm:justify-between">
                                <div className="flex min-w-0 flex-col gap-1">
                                    {/* Nome + tarja pequena do papel. O demo usa nomes de gente
                                        ("João Victor Alves" em vez de "Mecânico Demo"), e numa
                                        conferência de comissão mecânico e auxiliar aparecem juntos:
                                        a tarja é o que diz quem é quem sem roubar o lugar do nome. */}
                                    <span className="flex min-w-0 flex-wrap items-center gap-1.5">
                                        <span className="truncate font-medium text-primary">{m.nome}</span>
                                        <RoleBadge papel={m.papel} rotulo={m.papelRotulo} />
                                    </span>
                                    <span className="text-xs text-quaternary">
                                        {m.itens} {m.itens === 1 ? "item" : "itens"} · base {formatMoney(m.base)}
                                        {/* NIVEIS §3.3: o percentual da linha pode ser maior que o do
                                            catálogo por causa do nível. Sem esta frase, o fechamento
                                            vira discussão com a equipe sobre "a conta está errada". */}
                                        {m.nivelNome && m.acrescimoDoNivelPercentual !== null
                                            ? ` · nível ${m.nivelNome} soma ${m.acrescimoDoNivelPercentual.toLocaleString("pt-BR", { maximumFractionDigits: 2 })} p.p. hoje`
                                            : ""}
                                    </span>
                                </div>
                                <div className="flex flex-wrap items-center gap-2">
                                    {m.pendente > 0 && (
                                        <Badge type="color" color="warning" size="sm">
                                            {formatMoney(m.pendente)} pendente
                                        </Badge>
                                    )}
                                    {m.aprovado > 0 && (
                                        <Badge type="color" color="blue" size="sm">
                                            {formatMoney(m.aprovado)} aprovado
                                        </Badge>
                                    )}
                                    {m.pago > 0 && (
                                        <Badge type="color" color="success" size="sm">
                                            {formatMoney(m.pago)} pago
                                        </Badge>
                                    )}
                                    <span className="text-md font-semibold text-primary tabular-nums">{formatMoney(m.total)}</span>
                                </div>
                            </li>
                        ))}
                    </ul>
                </section>
            )}

            {daPagina.length > 0 && (
                <section className="flex flex-col gap-3">
                    <h2 className="text-md font-semibold text-primary">Item a item</h2>
                    <ul className="flex flex-col divide-y divide-secondary rounded-xl ring-1 ring-secondary ring-inset">
                        {daPagina.map((c) => (
                            <li key={c.id} className="flex flex-col gap-2 p-3 sm:flex-row sm:items-center sm:justify-between">
                                <div className="flex min-w-0 flex-col">
                                    <span className="truncate font-medium text-primary">{c.descricao}</span>
                                    <span className="text-xs text-quaternary">
                                        OS #{c.osNumero} · {c.mecanico} · base {formatMoney(c.base)} · {formatPercent(c.percent)}
                                        {c.entregueEm && ` · entregue ${new Date(c.entregueEm).toLocaleDateString("pt-BR")}`}
                                    </span>
                                </div>
                                <div className="flex items-center gap-2 sm:shrink-0">
                                    <Badge type="pill-color" color={COMISSAO_STATUS_COLORS[c.status]} size="sm">
                                        {c.statusRotulo}
                                    </Badge>
                                    <span className="font-semibold text-primary tabular-nums">{formatMoney(c.valor)}</span>
                                </div>
                            </li>
                        ))}
                    </ul>

                    {totalPaginas > 1 && <PaginationCardDefault page={pagina} total={totalPaginas} onPageChange={setPagina} />}
                </section>
            )}
        </div>
    );
}
