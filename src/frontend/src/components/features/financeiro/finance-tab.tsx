// Aba "Financeiro" do detalhe da OS (TELAS §3.6; FIN-01), registrada em `pages/financeiro/routes.tsx`
// com `registerOsTab({ key: "financeiro", module: "financeiro", order: 70 })`.
//
// A aba responde a pergunta do balcão: "esta OS está paga?". Nesta ordem: o número grande do saldo,
// o PIX para cobrar agora, a lista do que entrou (com estorno para quem pode) e as parcelas
// combinadas. O formulário de recebimento aparece só quando há saldo — numa OS quitada ele seria
// convite a lançar pagamento duplicado.
//
// O elemento registrado não recebe props: o `osId` vem de `useParams()`. Os dados vêm de
// `GET /api/financeiro/os/{osId}` (o detalhe da OS não traz pagamentos — API §7.0, decisão 2).
import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { BankNote01, Printer, Receipt } from "@untitledui/icons";
import { useParams } from "react-router";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { PaymentForm } from "@/components/features/financeiro/payment-form";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { PixCode } from "@/components/shared/pix-code";
import { SkeletonCard } from "@/components/shared/skeleton-card";
import { errorMessage } from "@/lib/api";
import type { PagamentoItem } from "@/lib/api/financeiro";
import { financeiroApi, financeiroKeys } from "@/lib/api/financeiro";
import { osKeys } from "@/lib/api/os";
import { useAuth } from "@/lib/auth";
import { MAX_MOTIVO_FINANCEIRO, PAGAMENTO_STATUS_COLORS, PARCELA_STATUS_COLORS, dataDeVencimento, tomDoVencimentoDaParcela } from "@/lib/labels/financeiro";
import { notify } from "@/lib/notify";
import { cx } from "@/utils/cx";
import { formatMoney } from "@/utils/money";

const TOM_DO_VENCIMENTO = {
    default: "text-tertiary",
    warning: "font-medium text-warning-primary",
    error: "font-medium text-error-primary",
} as const;

export function FinanceTab() {
    const { id = "" } = useParams();
    const { tenant } = useAuth();
    const queryClient = useQueryClient();
    const [emEstorno, setEmEstorno] = useState<PagamentoItem | null>(null);
    const [motivo, setMotivo] = useState("");

    const consulta = useQuery({
        queryKey: financeiroKeys.os(tenant?.id, id),
        queryFn: () => financeiroApi.daOs(id),
        enabled: !!id,
    });

    const estornar = useMutation({
        mutationFn: () => financeiroApi.estornar(emEstorno!.id, motivo.trim()),
        onSuccess: () => {
            queryClient.invalidateQueries({ queryKey: financeiroKeys.todas(tenant?.id) });
            // A OS mudou de PaidTotal/PaymentStatus: o detalhe e a pré-conferência da entrega leem isso.
            queryClient.invalidateQueries({ queryKey: osKeys.todas(tenant?.id) });
            notify.success("Pagamento estornado", "A linha original fica no histórico com a devolução ao lado.");
            setEmEstorno(null);
            setMotivo("");
        },
        onError: (e) => notify.warning("Não deu para estornar", errorMessage(e)),
    });

    if (consulta.isError) return <ErrorState error={consulta.error} onRetry={() => consulta.refetch()} isRetrying={consulta.isFetching} />;

    if (consulta.isLoading || !consulta.data) return <SkeletonCard lines={5} />;

    const dados = consulta.data;
    const temSaldo = dados.saldo > 0;

    return (
        <div className="flex flex-col gap-5">
            {/* Os três números que resumem a OS. 390 px: empilha. */}
            <section className="grid gap-3 sm:grid-cols-3">
                <Numero rotulo="Total da OS" valor={dados.total} />
                <Numero rotulo="Recebido" valor={dados.pago} tom="success" />
                <Numero rotulo="Saldo" valor={dados.saldo} tom={temSaldo ? "warning" : "default"} selo={dados.situacaoRotulo} />
            </section>

            {dados.sinalValor > 0 && (
                <p className="rounded-xl bg-warning-primary p-3 text-sm text-warning-primary">
                    Esta oficina pede <strong>{dados.sinalPercent.toLocaleString("pt-BR")}% de sinal</strong> para comprar peças:{" "}
                    {formatMoney(dados.sinalValor)} em aberto. O link do orçamento já mostra o valor ao cliente.
                </p>
            )}

            {/* O QR ESTÁTICO só aparece quando NÃO há intermediário: com Asaas/Stripe quem manda é o
                painel de cobrança dentro do formulário abaixo, que dá baixa sozinho. Mostrar os dois
                faria a recepção escolher entre um QR que se resolve e outro que exige conferir o
                extrato — e o cliente pagaria o errado. */}
            {temSaldo && !dados.pixAutomatico && (dados.pixCopiaECola || dados.pixQrSvg) && (
                <PixCode
                    copiaECola={dados.pixCopiaECola}
                    qrSvg={dados.pixQrSvg}
                    valor={dados.saldo}
                    titulo="Cobrar o saldo por PIX"
                    hint="Mostre o QR ao cliente ou envie o código. Depois de cair, registre o pagamento abaixo."
                />
            )}

            {temSaldo && dados.podeReceber && (
                <section className="flex flex-col gap-3 rounded-xl bg-secondary p-4">
                    <h3 className="text-sm font-semibold text-primary">Registrar recebimento</h3>
                    <PaymentForm dados={dados} semPix onRegistrado={() => queryClient.invalidateQueries({ queryKey: financeiroKeys.os(tenant?.id, id) })} />
                </section>
            )}

            <section className="flex flex-col gap-3">
                <h3 className="text-md font-semibold text-primary">Pagamentos</h3>

                {dados.pagamentos.length === 0 ? (
                    <EmptyState
                        compact
                        icon={BankNote01}
                        title="Nada recebido ainda"
                        description={
                            temSaldo
                                ? "O recebimento entra aqui assim que alguém registrar — no balcão, no passo Pagamento da entrega ou na baixa de uma parcela."
                                : "Esta OS não tem valor a cobrar."
                        }
                    />
                ) : (
                    <ul className="flex flex-col divide-y divide-secondary rounded-xl ring-1 ring-secondary ring-inset">
                        {dados.pagamentos.map((p) => (
                            <li key={p.id} className="flex flex-col gap-2 p-3 sm:flex-row sm:items-center sm:justify-between">
                                <div className="flex min-w-0 flex-col gap-1">
                                    <div className="flex flex-wrap items-center gap-2">
                                        <span className="font-medium text-primary">{p.tipoRotulo}</span>
                                        <span className="text-sm text-tertiary">
                                            {p.metodoRotulo}
                                            {p.parcelas > 1 && ` em ${p.parcelas}×`}
                                        </span>
                                        <Badge type="pill-color" color={PAGAMENTO_STATUS_COLORS[p.status]} size="sm">
                                            {p.statusRotulo}
                                        </Badge>
                                    </div>
                                    <p className="text-xs text-quaternary">
                                        {new Date(p.pagoEm).toLocaleString("pt-BR", { dateStyle: "short", timeStyle: "short" })}
                                        {p.recebidoPor && ` · ${p.recebidoPor}`}
                                        {p.referencia && ` · ${p.referencia}`}
                                        {p.troco !== null && p.troco > 0 && ` · troco ${formatMoney(p.troco)}`}
                                        {p.taxa !== null && p.taxa > 0 && ` · taxa ${formatMoney(p.taxa)} (líquido ${formatMoney(p.liquido)})`}
                                    </p>
                                    {p.observacao && <p className="text-xs text-tertiary">{p.observacao}</p>}
                                </div>

                                <div className="flex items-center gap-2 sm:shrink-0">
                                    <span className={cx("text-md font-semibold tabular-nums", p.conta ? "text-primary" : "text-quaternary line-through")}>
                                        {formatMoney(p.valor)}
                                    </span>
                                    <Button
                                        size="sm"
                                        color="link-gray"
                                        className="min-h-11"
                                        iconLeading={Printer}
                                        href={financeiroApi.reciboUrl(p.id)}
                                        target="_blank"
                                        rel="noopener noreferrer"
                                    >
                                        Recibo
                                    </Button>
                                    {p.podeEstornar && (
                                        <Button
                                            size="sm"
                                            color="link-destructive"
                                            className="min-h-11"
                                            onClick={() => {
                                                setMotivo("");
                                                setEmEstorno(p);
                                            }}
                                        >
                                            Estornar
                                        </Button>
                                    )}
                                </div>
                            </li>
                        ))}
                    </ul>
                )}
            </section>

            {dados.parcelas.length > 0 && (
                <section className="flex flex-col gap-3">
                    <h3 className="text-md font-semibold text-primary">Parcelas combinadas</h3>
                    <ul className="flex flex-col divide-y divide-secondary rounded-xl ring-1 ring-secondary ring-inset">
                        {dados.parcelas.map((p) => (
                            <li key={p.id} className="flex items-center justify-between gap-3 p-3">
                                <div className="flex min-w-0 flex-col">
                                    <span className="font-medium text-primary">
                                        {p.rotulo} · {dataDeVencimento(p.vencimento)}
                                    </span>
                                    <span className={cx("text-xs", TOM_DO_VENCIMENTO[tomDoVencimentoDaParcela(p.diasDeAtraso)])}>
                                        {p.vencimentoRotulo}
                                        {p.avisosEnviados > 0 &&
                                            ` · ${p.avisosEnviados} aviso${p.avisosEnviados > 1 ? "s" : ""} enviado${p.avisosEnviados > 1 ? "s" : ""}`}
                                    </span>
                                    {p.autorizadoPor && <span className="text-xs text-quaternary">Autorizado por {p.autorizadoPor}</span>}
                                </div>
                                <div className="flex items-center gap-2">
                                    <Badge type="pill-color" color={PARCELA_STATUS_COLORS[p.status]} size="sm">
                                        {p.statusRotulo}
                                    </Badge>
                                    <span className="font-semibold text-primary tabular-nums">{formatMoney(p.saldo || p.valor)}</span>
                                </div>
                            </li>
                        ))}
                    </ul>
                    <p className="text-xs text-quaternary">
                        A baixa das parcelas é feita em <strong>Financeiro › A receber</strong>, onde também fica a cobrança amigável.
                    </p>
                </section>
            )}

            {dados.comissoes > 0 && (
                <p className="flex items-center gap-2 text-sm text-tertiary">
                    <Receipt className="size-4 shrink-0" aria-hidden="true" />
                    Comissões lançadas nesta OS: <strong className="text-secondary">{formatMoney(dados.comissoes)}</strong>
                </p>
            )}

            <BottomSheet
                open={!!emEstorno}
                onClose={() => setEmEstorno(null)}
                isDismissable={!estornar.isPending}
                title="Estornar pagamento"
                description={
                    emEstorno
                        ? `${formatMoney(emEstorno.valor)} em ${emEstorno.metodoRotulo}. A linha original fica no histórico e a devolução entra ao lado.`
                        : undefined
                }
                footer={
                    <div className="flex flex-col gap-2 sm:flex-row sm:justify-end">
                        <Button size="lg" color="secondary" className="min-h-11" onClick={() => setEmEstorno(null)} isDisabled={estornar.isPending}>
                            Voltar
                        </Button>
                        <Button
                            size="lg"
                            color="primary-destructive"
                            className="min-h-11"
                            isDisabled={motivo.trim().length < 3}
                            isLoading={estornar.isPending}
                            onClick={() => estornar.mutate()}
                        >
                            Estornar
                        </Button>
                    </div>
                }
            >
                <Input
                    label="Motivo do estorno"
                    value={motivo}
                    onChange={setMotivo}
                    placeholder="Ex.: cobrança em duplicidade"
                    maxLength={MAX_MOTIVO_FINANCEIRO}
                    isRequired
                    hint="Fica no histórico da OS e no recibo."
                />
            </BottomSheet>
        </div>
    );
}

/** Um dos três números do topo. Dinheiro sempre por `formatMoney` (nunca `toFixed`). */
function Numero({ rotulo, valor, tom = "default", selo }: { rotulo: string; valor: number; tom?: "default" | "success" | "warning"; selo?: string }) {
    const cor = tom === "success" ? "text-success-primary" : tom === "warning" ? "text-warning-primary" : "text-primary";

    return (
        <div className="flex flex-col gap-1 rounded-xl bg-primary p-4 ring-1 ring-secondary ring-inset">
            <p className="text-xs font-medium tracking-wide text-tertiary uppercase">{rotulo}</p>
            <p className={cx("text-display-xs font-semibold tabular-nums", cor)}>{formatMoney(valor)}</p>
            {selo && <p className="text-xs text-tertiary">{selo}</p>}
        </div>
    );
}
