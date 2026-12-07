// Barra de totais do orçamento (PLANO §3.23: `TotalsBar { totals, actions }`; TELAS §3.7).
// Fica STICKY no rodapé enquanto o balcão monta o orçamento: serviços, peças, terceiros, taxas,
// desconto e total, com o aviso de limite de desconto (RN-13) quando passa.
//
// No mobile a barra sobe acima da safe-area e mostra só o total + as ações; os detalhes abrem num
// toque ("Ver detalhes"), porque em 390 px seis linhas de valor roubariam a tela do editor.
import { type ReactNode, useState } from "react";
import { AlertTriangle, ChevronDown, ChevronUp } from "@untitledui/icons";
import { cx } from "@/utils/cx";
import { formatMoney } from "@/utils/money";

export interface TotalsBarTotals {
    maoDeObra: number;
    pecas: number;
    taxas: number;
    terceiros: number;
    descontos: number;
    total: number;
    /** Soma dos itens aprovados; aparece como linha extra quando há aprovação parcial. */
    aprovado?: number;
    percentualDesconto?: number;
    limiteDescontoPercent?: number;
    descontoAcimaDoLimite?: boolean;
    /** `"nivel"` quando o limite efetivo veio do nível de quem está olhando (NIVEIS §3.3). */
    limiteDescontoFonte?: "oficina" | "nivel";
}

export interface TotalsBarProps {
    totals: TotalsBarTotals;
    /** Botões à direita (desktop) ou no rodapé (mobile). */
    actions?: ReactNode;
    /** Texto do indicador de salvamento automático ("Salvo", "Salvando…"). */
    status?: ReactNode;
    /** Mostra a linha "Aprovado" (faz sentido depois de o cliente decidir). */
    showApproved?: boolean;
    /** `false` desliga o `sticky` (dentro de modal ou impressão). */
    sticky?: boolean;
    className?: string;
}

interface Linha {
    label: string;
    valor: number;
    negativo?: boolean;
}

export function TotalsBar({ totals, actions, status, showApproved, sticky = true, className }: TotalsBarProps) {
    const [aberto, setAberto] = useState(false);

    const linhas: Linha[] = [
        { label: "Serviços", valor: totals.maoDeObra },
        { label: "Peças", valor: totals.pecas },
        { label: "Serviços de terceiros", valor: totals.terceiros },
        { label: "Taxas", valor: totals.taxas },
        { label: "Descontos", valor: totals.descontos, negativo: true },
    ].filter((l) => l.valor !== 0);

    if (showApproved && totals.aprovado !== undefined) linhas.push({ label: "Aprovado", valor: totals.aprovado });

    const limite = totals.limiteDescontoPercent ?? 0;
    const percentual = totals.percentualDesconto ?? 0;

    return (
        <div className={cx("z-10 border-t border-secondary bg-primary", sticky && "sticky bottom-0 pb-[max(0px,env(safe-area-inset-bottom))]", className)}>
            {totals.descontoAcimaDoLimite && (
                <div role="status" className="flex items-start gap-2 border-b border-warning bg-warning-primary px-4 py-2 text-sm text-warning-primary lg:px-6">
                    <AlertTriangle className="mt-0.5 size-4 shrink-0" />
                    <span>
                        O desconto chegou a {percentual.toLocaleString("pt-BR", { maximumFractionDigits: 2 })} % e o limite sem aprovação é{" "}
                        {limite.toLocaleString("pt-BR", { maximumFractionDigits: 2 })} %{totals.limiteDescontoFonte === "nivel" ? " (do seu nível)" : ""}. Só o
                        gerente ou o dono pode aplicar.
                    </span>
                </div>
            )}

            {/* Detalhes: sempre visíveis no desktop, sob demanda no mobile. */}
            <div className={cx("px-4 lg:px-6", aberto ? "block" : "hidden lg:block")}>
                <dl className="flex flex-col gap-1 py-3 lg:flex-row lg:flex-wrap lg:items-center lg:gap-x-6">
                    {linhas.map((linha) => (
                        <div key={linha.label} className="flex items-center justify-between gap-3 lg:justify-start">
                            <dt className="text-sm text-tertiary">{linha.label}</dt>
                            <dd className="text-sm font-medium text-secondary tabular-nums">
                                {linha.negativo && linha.valor > 0 ? "−" : ""}
                                {formatMoney(Math.abs(linha.valor))}
                            </dd>
                        </div>
                    ))}
                    {linhas.length === 0 && <dt className="py-1 text-sm text-tertiary">Nenhum item no orçamento ainda.</dt>}
                </dl>
            </div>

            <div className="flex flex-col gap-3 px-4 py-3 lg:flex-row lg:items-center lg:justify-between lg:px-6">
                <div className="flex items-center justify-between gap-3 lg:justify-start lg:gap-4">
                    <div className="flex flex-col">
                        <span className="text-xs text-tertiary">Total</span>
                        <span className="text-xl font-semibold text-primary tabular-nums">{formatMoney(totals.total)}</span>
                    </div>
                    {status && <span className="text-xs text-tertiary">{status}</span>}
                    <button
                        type="button"
                        onClick={() => setAberto((v) => !v)}
                        aria-expanded={aberto}
                        className="flex min-h-11 items-center gap-1 rounded-lg px-2 text-sm font-medium text-brand-secondary lg:hidden"
                    >
                        {aberto ? "Ocultar" : "Ver detalhes"}
                        {aberto ? <ChevronDown className="size-4" /> : <ChevronUp className="size-4" />}
                    </button>
                </div>

                {actions && <div className="flex flex-col gap-2 sm:flex-row sm:items-center sm:justify-end">{actions}</div>}
            </div>
        </div>
    );
}
