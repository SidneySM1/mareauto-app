// Cobrança PIX com intermediário (FIN-09), no balcão: gera o QR, acompanha sozinho e avisa quando
// o dinheiro cai.
//
// A decisão que molda o componente: ENQUANTO A COBRANÇA ESTÁ PENDENTE, ELE PERGUNTA. O webhook do
// provedor é o caminho normal da baixa, mas depende de a URL estar cadastrada, de a internet da
// oficina estar de pé e de o provedor não estar atrasado — e no balcão tem gente esperando com o
// celular na mão. Então a tela consulta a cada 4 segundos (`GET /financeiro/cobrancas/{id}`, que já
// pergunta ao provedor) e para no instante em que sai de "pendente". Sem isso, a recepção ficaria
// recarregando a página.
//
// O botão de cancelar existe porque o caso mais comum do mundo real é o cliente desistir do PIX e
// pagar no cartão. Cancelar aqui NÃO cancela no provedor de propósito: se o PIX cair depois, o
// webhook ainda acha a cobrança e o crédito não se perde (estorno é reversível; crédito órfão não).
import { useEffect } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { CheckCircle, QrCode01, RefreshCw01, XClose } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { PixCode } from "@/components/shared/pix-code";
import { errorMessage } from "@/lib/api";
import { type CobrancaPix, financeiroApi, financeiroKeys } from "@/lib/api/financeiro";
import { osKeys } from "@/lib/api/os";
import { useAuth } from "@/lib/auth";
import { COBRANCA_STATUS_COLORS } from "@/lib/labels/financeiro";
import { notify } from "@/lib/notify";
import { formatMoney } from "@/utils/money";

/** De quanto em quanto a tela pergunta se o PIX caiu, enquanto o cliente está no balcão. */
const INTERVALO_MS = 4_000;

export interface PixChargePanelProps {
    osId: string;
    /** Cobrança já aberta (vem de `GET /financeiro/os/{osId}`), ou null para só mostrar o botão. */
    cobranca: CobrancaPix | null;
    /** Valor a cobrar — o saldo da OS. */
    valor: number;
    /** Nome do provedor para o texto ("Asaas", "Stripe"). */
    provedorRotulo: string;
    podeReceber: boolean;
    /** Chamado quando o PIX é confirmado: o passo da entrega libera o avanço. */
    onPago?: () => void;
}

export function PixChargePanel({ osId, cobranca, valor, provedorRotulo, podeReceber, onPago }: PixChargePanelProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();

    const pendente = cobranca?.situacao === "Pending";

    // Enquanto pendente, pergunta de 4 em 4 segundos. `enabled` desliga sozinho quando o status muda.
    const acompanhamento = useQuery({
        queryKey: financeiroKeys.cobranca(tenant?.id, cobranca?.id ?? "nenhuma"),
        queryFn: () => financeiroApi.verCobranca(cobranca!.id),
        enabled: !!cobranca && pendente,
        refetchInterval: INTERVALO_MS,
        refetchIntervalInBackground: false,
    });

    const atual = acompanhamento.data ?? cobranca;

    // Caiu: avisa, recarrega a OS (saldo e PaymentStatus mudaram) e libera o passo da entrega.
    useEffect(() => {
        if (atual?.situacao !== "Paid") return;

        notify.success(`PIX de ${formatMoney(atual.valor)} confirmado`, `Baixa automática pelo ${atual.provedorRotulo}`);
        queryClient.invalidateQueries({ queryKey: financeiroKeys.todas(tenant?.id) });
        queryClient.invalidateQueries({ queryKey: osKeys.todas(tenant?.id) });
        onPago?.();
        // `onPago` fora das dependências: muitas telas passam função nova a cada render.
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [atual?.situacao, atual?.id]);

    const criar = useMutation({
        mutationFn: () => financeiroApi.criarCobranca(osId, valor),
        onSuccess: () => queryClient.invalidateQueries({ queryKey: financeiroKeys.os(tenant?.id, osId) }),
        onError: (e) => notify.warning("Não deu para gerar a cobrança", errorMessage(e)),
    });

    const cancelar = useMutation({
        mutationFn: () => financeiroApi.cancelarCobranca(atual!.id),
        onSuccess: () => {
            notify.success("Cobrança cancelada", "Receba por outra forma abaixo.");
            queryClient.invalidateQueries({ queryKey: financeiroKeys.os(tenant?.id, osId) });
        },
        onError: (e) => notify.warning("Não deu para cancelar", errorMessage(e)),
    });

    // ── Sem cobrança: só o convite ─────────────────────────────────────────
    if (!atual || atual.situacao === "Cancelled" || atual.situacao === "Expired" || atual.situacao === "Failed") {
        return (
            <section className="flex flex-col gap-3 rounded-xl bg-primary p-4 ring-1 ring-secondary ring-inset">
                <header className="flex flex-col gap-0.5">
                    <h3 className="text-sm font-semibold text-primary">Cobrar por PIX ({provedorRotulo})</h3>
                    <p className="text-xs text-tertiary">
                        O QR é gerado no {provedorRotulo} e a baixa entra na OS sozinha quando o PIX cair — ninguém precisa conferir extrato.
                    </p>
                </header>

                {atual && (
                    <p className="rounded-lg bg-secondary px-3 py-2 text-sm text-secondary">
                        A cobrança anterior está {atual.situacaoRotulo.toLowerCase()}. Pode gerar outra.
                    </p>
                )}

                <Button
                    size="lg"
                    iconLeading={QrCode01}
                    className="min-h-11 w-full sm:w-auto"
                    isDisabled={!podeReceber || valor <= 0}
                    isLoading={criar.isPending}
                    onClick={() => criar.mutate()}
                >
                    Gerar cobrança de {formatMoney(valor)}
                </Button>
            </section>
        );
    }

    // ── Pago ───────────────────────────────────────────────────────────────
    if (atual.situacao === "Paid") {
        return (
            <section className="flex items-start gap-3 rounded-xl bg-success-primary p-4 ring-1 ring-success_subtle ring-inset" aria-live="polite">
                <CheckCircle className="mt-0.5 size-5 shrink-0 text-fg-success-primary" aria-hidden="true" />
                <div className="flex flex-col gap-0.5">
                    <p className="text-sm font-semibold text-primary">PIX de {formatMoney(atual.valor)} confirmado</p>
                    <p className="text-xs text-tertiary">Baixa automática pelo {atual.provedorRotulo}. Já está no extrato da OS.</p>
                </div>
            </section>
        );
    }

    // ── Pendente: QR + acompanhamento ──────────────────────────────────────
    return (
        <div className="flex flex-col gap-3">
            <PixCode
                copiaECola={atual.copiaECola}
                qrSvg={null}
                qrPngBase64={atual.qrImagemBase64}
                valor={atual.valor}
                titulo={`Cobrança PIX (${atual.provedorRotulo})`}
                hint="O cliente aponta a câmera ou copia o código."
                rodape="A baixa entra na OS sozinha quando o PIX cair — não precisa registrar à mão."
            />

            <div className="flex flex-wrap items-center gap-2">
                <Badge color={COBRANCA_STATUS_COLORS[atual.situacao]} size="sm" type="pill-color">
                    {atual.situacaoRotulo}
                </Badge>

                <span className="text-xs text-quaternary" aria-live="polite">
                    {acompanhamento.isFetching ? "Conferindo…" : "Conferindo de poucos em poucos segundos"}
                </span>

                <Button
                    size="sm"
                    color="tertiary"
                    iconLeading={RefreshCw01}
                    className="ml-auto min-h-11"
                    isLoading={acompanhamento.isFetching}
                    onClick={() => acompanhamento.refetch()}
                >
                    Conferir agora
                </Button>

                {podeReceber && (
                    <Button
                        size="sm"
                        color="link-destructive"
                        iconLeading={XClose}
                        className="min-h-11"
                        isLoading={cancelar.isPending}
                        onClick={() => cancelar.mutate()}
                    >
                        Cancelar cobrança
                    </Button>
                )}
            </div>
        </div>
    );
}
