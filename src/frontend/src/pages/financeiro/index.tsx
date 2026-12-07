// /financeiro · Hoje · Dono, Gerente, Financeiro (TELAS §3.20; API §18; FIN-01).
//
// A tela responde "como foi o caixa hoje?" e, na mesma olhada, "o que não pode sair sem receber?".
// Por isso os KPIs vêm primeiro (recebido, a receber, vencido), a quebra POR FORMA vem logo abaixo —
// é o número que a pessoa confere contra a maquininha e o extrato do PIX, porque não há conciliação
// automática na v1 (INTEGRACOES §7) — e a lista de OS prontas sem pagamento fecha a tela, já que é a
// única parte em que há algo a FAZER.
//
// O seletor de dia olha para trás (ontem, anteontem): o fechamento de caixa acontece no dia seguinte.
import { useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { AlertCircle, BankNote01, Clock, TrendUp02 } from "@untitledui/icons";
import { useNavigate } from "react-router";
import { Button } from "@/components/base/buttons/button";
import { AbasDoFinanceiro } from "@/components/features/financeiro/abas";
import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { FilterBar } from "@/components/shared/filter-bar";
import { type KpiItem, KpiStrip } from "@/components/shared/kpi-strip";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { financeiroApi, financeiroKeys } from "@/lib/api/financeiro";
import { useAuth } from "@/lib/auth";
import { dataDeVencimento, hojeMaisDias } from "@/lib/labels/financeiro";
import { keepWithin } from "@/lib/query";
import { formatMoney } from "@/utils/money";

/** Dias que o seletor oferece. O fechamento de caixa é sempre sobre um dia fechado. */
const DIAS = [
    { id: "0", label: "Hoje" },
    { id: "-1", label: "Ontem" },
    { id: "-2", label: "Anteontem" },
    { id: "-7", label: "7 dias atrás" },
] as const;

export default function FinanceiroPage() {
    const { tenant } = useAuth();
    const navigate = useNavigate();
    const [offset, setOffset] = useState("0");

    const data = useMemo(() => hojeMaisDias(Number(offset)), [offset]);

    const consulta = useQuery({
        queryKey: financeiroKeys.resumo(tenant?.id, data),
        queryFn: () => financeiroApi.resumo(data),
        placeholderData: keepWithin(tenant?.id ?? null),
    });

    const resumo = consulta.data;

    const kpis: KpiItem[] = [
        {
            key: "recebido",
            label: offset === "0" ? "Recebido hoje" : `Recebido em ${dataDeVencimento(data)}`,
            value: formatMoney(resumo?.recebidoBruto ?? 0),
            hint:
                resumo && resumo.recebidoLiquido !== resumo.recebidoBruto
                    ? `${formatMoney(resumo.recebidoLiquido)} líquido (taxas descontadas)`
                    : "Bruto, antes das taxas",
            icon: BankNote01,
            tone: "success",
        },
        {
            key: "receber",
            label: "A receber",
            value: formatMoney(resumo?.aReceber ?? 0),
            hint: "Parcelas em aberto",
            icon: Clock,
            href: "/financeiro/receber",
        },
        {
            key: "vencido",
            label: "Vencido",
            value: formatMoney(resumo?.vencido ?? 0),
            hint: resumo?.parcelasVencidas ? `${resumo.parcelasVencidas} parcela(s)` : "Nada em atraso",
            icon: AlertCircle,
            tone: resumo?.vencido ? "error" : "success",
            href: "/financeiro/receber?filtro=vencidas",
        },
        {
            key: "comissoes",
            label: "Comissões do mês",
            value: formatMoney(resumo?.comissoesPendentes ?? 0),
            hint: "Pendentes de fechamento",
            icon: TrendUp02,
            href: "/financeiro/comissoes",
        },
    ];

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-col gap-1">
                <h1 className="text-display-xs font-semibold text-primary">Financeiro</h1>
                <p className="text-md text-tertiary">O que entrou, o que falta receber e o que não pode sair do pátio sem pagamento.</p>
            </header>

            <AbasDoFinanceiro atual="hoje" />

            <KpiStrip items={kpis} isLoading={consulta.isPending} columns={4} />

            <FilterBar aria-label="Dia do resumo" options={DIAS.map((d) => ({ id: d.id, label: d.label }))} value={offset} onChange={setOffset} />

            {consulta.isError && <ErrorState error={consulta.error} onRetry={() => consulta.refetch()} isRetrying={consulta.isFetching} />}

            {consulta.isPending && <SkeletonList count={3} variant="card" />}

            {resumo && (
                <>
                    <section className="flex flex-col gap-3">
                        <h2 className="text-md font-semibold text-primary">Recebido por forma</h2>

                        {resumo.porForma.length === 0 ? (
                            <p className="rounded-xl bg-secondary p-4 text-sm text-secondary">
                                Nenhum recebimento neste dia. Os pagamentos aparecem aqui assim que alguém registrar no balcão ou na entrega.
                            </p>
                        ) : (
                            <ul className="flex flex-col divide-y divide-secondary rounded-xl ring-1 ring-secondary ring-inset">
                                {resumo.porForma.map((f) => (
                                    <li key={f.metodo} className="flex items-center justify-between gap-3 p-3">
                                        <div className="flex min-w-0 flex-col">
                                            <span className="font-medium text-primary">{f.metodoRotulo}</span>
                                            <span className="text-xs text-quaternary">
                                                {f.quantidade} {f.quantidade === 1 ? "recebimento" : "recebimentos"}
                                                {f.liquido !== f.bruto && ` · líquido ${formatMoney(f.liquido)}`}
                                            </span>
                                        </div>
                                        <span className="font-semibold text-primary tabular-nums">{formatMoney(f.bruto)}</span>
                                    </li>
                                ))}
                                {resumo.estornado > 0 && (
                                    <li className="flex items-center justify-between gap-3 p-3">
                                        <span className="font-medium text-error-primary">Estornos do dia</span>
                                        <span className="font-semibold text-error-primary tabular-nums">− {formatMoney(resumo.estornado)}</span>
                                    </li>
                                )}
                            </ul>
                        )}
                    </section>

                    <section className="flex flex-col gap-3">
                        <h2 className="text-md font-semibold text-primary">Prontas sem pagamento</h2>

                        {resumo.prontasSemPagamento.length === 0 ? (
                            <EmptyState
                                compact
                                icon={BankNote01}
                                title="Nenhum carro pronto esperando pagamento"
                                description="Toda OS pronta está quitada ou com pagamento combinado. É assim que o pátio deve ficar."
                            />
                        ) : (
                            <ul className="flex flex-col divide-y divide-secondary rounded-xl ring-1 ring-secondary ring-inset">
                                {resumo.prontasSemPagamento.map((os) => (
                                    <li key={os.osId} className="flex flex-col gap-2 p-3 sm:flex-row sm:items-center sm:justify-between">
                                        <div className="flex min-w-0 flex-col">
                                            <span className="font-medium text-primary">
                                                OS #{os.numero} · {os.cliente}
                                            </span>
                                            <span className="text-xs text-quaternary">
                                                Total {formatMoney(os.total)}
                                                {os.prontaEm &&
                                                    ` · pronta desde ${new Date(os.prontaEm).toLocaleString("pt-BR", {
                                                        dateStyle: "short",
                                                        timeStyle: "short",
                                                    })}`}
                                            </span>
                                        </div>
                                        <div className="flex items-center gap-3 sm:shrink-0">
                                            <span className="font-semibold text-warning-primary tabular-nums">{formatMoney(os.saldo)}</span>
                                            <Button size="sm" color="secondary" className="min-h-11" onClick={() => navigate(`/os/${os.osId}?aba=financeiro`)}>
                                                Cobrar
                                            </Button>
                                        </div>
                                    </li>
                                ))}
                            </ul>
                        )}
                    </section>

                    <p className="text-xs text-quaternary">
                        A conciliação é manual: o sistema não lê o extrato do banco nem da maquininha. Confira estes totais contra o aplicativo da sua conta
                        antes de fechar o caixa.
                    </p>
                </>
            )}
        </div>
    );
}
