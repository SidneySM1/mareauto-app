// Passo "Pagamento" da entrega (TELAS §3.9, passo 2; FIN-02), registrado em
// `pages/financeiro/routes.tsx` com `registerDeliveryStep({ key: "pagamento", order: 20 })`.
//
// O elemento registrado NÃO recebe props (o registro guarda um ReactNode): o `osId` vem de
// `useParams()`, como nas abas do próprio módulo `os`. E os dados vêm de
// `GET /api/financeiro/os/{osId}` — o detalhe da OS não traz pagamentos (API §7.0, decisão 2), cada
// aba busca o que é dela.
//
// POR QUE ESTE PASSO REGISTRA O PAGAMENTO EM VEZ DE MANDAR NO CORPO DA ENTREGA: o
// `POST /api/os/{id}/entrega` do módulo `os` não recebe daqui nem `pagamentos` nem `pagarDepois`
// (o corpo é montado em `pages/os/entrega.tsx`, arquivo de outro módulo). Então o pagamento é
// registrado AQUI, nas rotas do financeiro, e a entrega enxerga o resultado em
// `ServiceOrder.PaidTotal`/`PaymentStatus`, que é exatamente o que RN-26 confere. A consequência
// prática: ao sair deste passo a OS já está quitada (ou com acordo), e o botão "Entregar veículo" do
// último passo passa sem 400 `pagamento_pendente`.
import { useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { AlertCircle, CalendarCheck01, CheckCircle } from "@untitledui/icons";
import { useParams } from "react-router";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { PagarDepoisSheet } from "@/components/features/financeiro/pagar-depois-sheet";
import { PaymentForm } from "@/components/features/financeiro/payment-form";
import { ErrorState } from "@/components/shared/error-state";
import { SkeletonCard } from "@/components/shared/skeleton-card";
import { financeiroApi, financeiroKeys } from "@/lib/api/financeiro";
import { useAuth } from "@/lib/auth";
import { PARCELA_STATUS_COLORS, dataDeVencimento } from "@/lib/labels/financeiro";
import { useModuleEnabled } from "@/lib/settings";
import { formatMoney } from "@/utils/money";

export function PaymentStep() {
    const { id = "" } = useParams();
    const { tenant } = useAuth();
    const queryClient = useQueryClient();
    const financeiroLigado = useModuleEnabled("financeiro");
    const [pagarDepoisAberto, setPagarDepoisAberto] = useState(false);

    const consulta = useQuery({
        queryKey: financeiroKeys.os(tenant?.id, id),
        queryFn: () => financeiroApi.daOs(id),
        enabled: !!id && financeiroLigado,
    });

    // Defesa: o passo só é registrado com o módulo ligado, mas alguém pode desligar com a tela aberta.
    if (!financeiroLigado) {
        return <p className="rounded-xl bg-secondary p-4 text-sm text-secondary">O módulo Financeiro está desligado. A entrega segue sem cobrança.</p>;
    }

    if (consulta.isError) return <ErrorState error={consulta.error} onRetry={() => consulta.refetch()} isRetrying={consulta.isFetching} />;

    if (consulta.isLoading || !consulta.data) return <SkeletonCard lines={5} />;

    const dados = consulta.data;
    const quitado = dados.saldo <= 0;
    const combinado = dados.situacao === "Later";
    const liberado = quitado || combinado;
    const parcelasAbertas = dados.parcelas.filter((p) => p.status === "Pending" || p.status === "Overdue");

    function recarregar() {
        queryClient.invalidateQueries({ queryKey: financeiroKeys.os(tenant?.id, id) });
    }

    return (
        <div className="flex flex-col gap-5">
            {/* A faixa de estado é o que a recepção lê primeiro: pode entregar ou não? */}
            <section
                className={`flex flex-col gap-2 rounded-xl p-4 sm:flex-row sm:items-center sm:justify-between ${
                    liberado ? "bg-success-primary" : "bg-warning-primary"
                }`}
            >
                <div className="flex items-start gap-3">
                    {liberado ? (
                        <CheckCircle className="mt-0.5 size-5 shrink-0 text-success-primary" aria-hidden="true" />
                    ) : (
                        <AlertCircle className="mt-0.5 size-5 shrink-0 text-warning-primary" aria-hidden="true" />
                    )}
                    <div className="flex flex-col">
                        <p className={`text-sm font-semibold ${liberado ? "text-success-primary" : "text-warning-primary"}`}>
                            {quitado ? "Pagamento completo" : combinado ? "Pagamento combinado para depois" : `Faltam ${formatMoney(dados.saldo)}`}
                        </p>
                        <p className={`text-sm ${liberado ? "text-success-primary" : "text-warning-primary"}`}>
                            Total {formatMoney(dados.total)} · recebido {formatMoney(dados.pago)}
                            {dados.sinalValor > 0 && ` · sinal de ${formatMoney(dados.sinalValor)} em aberto`}
                        </p>
                    </div>
                </div>
                <Badge type="pill-color" color={liberado ? "success" : "warning"} size="lg" className="self-start sm:self-auto">
                    {dados.situacaoRotulo}
                </Badge>
            </section>

            {!liberado && (
                <>
                    <PaymentForm dados={dados} onRegistrado={recarregar} />

                    {dados.podePagarDepois && (
                        <div className="flex flex-col gap-2 border-t border-secondary pt-4 sm:flex-row sm:items-center sm:justify-between">
                            <p className="text-sm text-tertiary">O cliente não vai pagar agora? Combine as parcelas — fica registrado quem autorizou.</p>
                            <Button
                                size="lg"
                                color="secondary"
                                className="min-h-11 sm:shrink-0"
                                iconLeading={CalendarCheck01}
                                onClick={() => setPagarDepoisAberto(true)}
                            >
                                Pagar depois
                            </Button>
                        </div>
                    )}
                </>
            )}

            {/* Pagamentos já registrados nesta OS: a conferência de quem recebeu antes. */}
            {dados.pagamentos.length > 0 && (
                <section className="flex flex-col gap-2">
                    <h4 className="text-xs font-semibold tracking-wide text-tertiary uppercase">Já recebido nesta OS</h4>
                    <ul className="flex flex-col divide-y divide-secondary rounded-xl bg-secondary px-3">
                        {dados.pagamentos.map((p) => (
                            <li key={p.id} className="flex items-center justify-between gap-3 py-2.5 text-sm">
                                <span className="flex min-w-0 flex-col">
                                    <span className="truncate text-secondary">
                                        {p.tipoRotulo} · {p.metodoRotulo}
                                        {p.parcelas > 1 && ` ${p.parcelas}×`}
                                    </span>
                                    <span className="text-xs text-quaternary">{p.statusRotulo}</span>
                                </span>
                                <span className={`font-medium tabular-nums ${p.conta ? "text-primary" : "text-quaternary line-through"}`}>
                                    {formatMoney(p.valor)}
                                </span>
                            </li>
                        ))}
                    </ul>
                </section>
            )}

            {parcelasAbertas.length > 0 && (
                <section className="flex flex-col gap-2">
                    <h4 className="text-xs font-semibold tracking-wide text-tertiary uppercase">Parcelas combinadas</h4>
                    <ul className="flex flex-col divide-y divide-secondary rounded-xl bg-secondary px-3">
                        {parcelasAbertas.map((p) => (
                            <li key={p.id} className="flex items-center justify-between gap-3 py-2.5 text-sm">
                                <span className="flex min-w-0 flex-col">
                                    <span className="text-secondary">
                                        {p.rotulo} · vence {dataDeVencimento(p.vencimento)}
                                    </span>
                                    {p.autorizadoPor && <span className="text-xs text-quaternary">Autorizado por {p.autorizadoPor}</span>}
                                </span>
                                <span className="flex items-center gap-2">
                                    <Badge type="pill-color" color={PARCELA_STATUS_COLORS[p.status]} size="sm">
                                        {p.statusRotulo}
                                    </Badge>
                                    <span className="font-medium text-primary tabular-nums">{formatMoney(p.saldo)}</span>
                                </span>
                            </li>
                        ))}
                    </ul>
                </section>
            )}

            <PagarDepoisSheet dados={dados} open={pagarDepoisAberto} onClose={() => setPagarDepoisAberto(false)} onCombinado={recarregar} />
        </div>
    );
}
