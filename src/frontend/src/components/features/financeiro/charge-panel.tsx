// Cobrança com intermediário (FIN-09), no balcão: escolhe o meio, gera, acompanha sozinho e avisa
// quando o dinheiro cai.
//
// O ARTEFATO MUDA COM O MEIO, e é isso que organiza o componente:
//   PIX     → QR grande + copia-e-cola. O cliente aponta a câmera ali mesmo.
//   Boleto  → linha digitável para copiar + link do PDF. Compensa em dias, então o texto não promete
//             baixa imediata.
//   Cartão  → SÓ o link da página do provedor. Número de cartão nunca é digitado aqui: é a diferença
//             entre a oficina estar fora do escopo de PCI-DSS ou dentro dele.
//   Cliente
//   escolhe → link aberto, para mandar por WhatsApp.
//
// A segunda decisão: ENQUANTO A COBRANÇA ESTÁ PENDENTE, A TELA PERGUNTA. O webhook do provedor é o
// caminho normal da baixa, mas depende de a URL estar cadastrada, de a internet da oficina estar de
// pé e de o provedor não estar atrasado — e no balcão tem gente esperando. Então consulta a cada 4
// segundos e para no instante em que sai de "pendente".
//
// O botão de cancelar existe porque o caso mais comum do mundo real é o cliente desistir e pagar de
// outra forma. Cancelar aqui NÃO cancela no provedor de propósito: se o pagamento cair depois, o
// webhook ainda acha a cobrança e o crédito não se perde (estorno é reversível; crédito órfão não).
import { useEffect, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Bank, CheckCircle, CreditCard01, LinkExternal01, QrCode01, RefreshCw01, XClose } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Select } from "@/components/base/select/select";
import { ChipGroup } from "@/components/shared/chip-group";
import { CopyButton } from "@/components/shared/copy-button";
import { PixCode } from "@/components/shared/pix-code";
import { errorMessage } from "@/lib/api";
import { type Cobranca, financeiroApi, financeiroKeys } from "@/lib/api/financeiro";
import { osKeys } from "@/lib/api/os";
import type { PaymentMethod } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { COBRANCA_STATUS_COLORS, PAGAMENTO_FORMA_LABELS } from "@/lib/labels/financeiro";
import { notify } from "@/lib/notify";
import { formatMoney } from "@/utils/money";

/** De quanto em quanto a tela pergunta se o dinheiro caiu, enquanto o cliente está no balcão. */
const INTERVALO_MS = 4_000;

/** Valor do chip "o cliente escolhe" (o `null` do backend não cabe num id de chip). */
const ESCOLHE = "escolhe";

const ICONE: Record<string, typeof QrCode01> = {
    Pix: QrCode01,
    Credit: CreditCard01,
    Boleto: Bank,
};

export interface ChargePanelProps {
    osId: string;
    /** Cobrança já aberta (vem de `GET /financeiro/os/{osId}`), ou null para só mostrar o convite. */
    cobranca: Cobranca | null;
    /** Valor a cobrar — o saldo da OS. */
    valor: number;
    /** Nome do provedor para o texto ("Asaas", "Stripe"). */
    provedorRotulo: string;
    /** Meios habilitados pela oficina (vazio = sem intermediário). */
    meios: PaymentMethod[];
    maxParcelas: number;
    permiteClienteEscolher: boolean;
    podeReceber: boolean;
    /** Chamado quando o pagamento é confirmado: o passo da entrega libera o avanço. */
    onPago?: () => void;
}

export function ChargePanel({ osId, cobranca, valor, provedorRotulo, meios, maxParcelas, permiteClienteEscolher, podeReceber, onPago }: ChargePanelProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();

    // PIX primeiro quando houver: é o que mais entra e o único que resolve no balcão na hora.
    const [meio, setMeio] = useState<string>(meios[0] ?? ESCOLHE);
    const [parcelas, setParcelas] = useState("1");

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

        notify.success(`${formatMoney(atual.valor)} confirmado`, `Baixa automática pelo ${atual.provedorRotulo}`);
        queryClient.invalidateQueries({ queryKey: financeiroKeys.todas(tenant?.id) });
        queryClient.invalidateQueries({ queryKey: osKeys.todas(tenant?.id) });
        onPago?.();
        // `onPago` fora das dependências: muitas telas passam função nova a cada render.
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [atual?.situacao, atual?.id]);

    const criar = useMutation({
        mutationFn: () => financeiroApi.criarCobranca(osId, valor, meio === ESCOLHE ? null : (meio as PaymentMethod), meio === "Credit" ? Number(parcelas) : 1),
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

    const opcoesDeMeio = [
        ...meios.map((m) => ({ id: m as string, label: PAGAMENTO_FORMA_LABELS[m] })),
        ...(permiteClienteEscolher ? [{ id: ESCOLHE, label: "O cliente escolhe" }] : []),
    ];

    const opcoesDeParcela = Array.from({ length: Math.max(1, maxParcelas) }, (_, i) => {
        const n = i + 1;
        return {
            id: String(n),
            label: n === 1 ? "À vista" : `${n}×`,
            supportingText: n > 1 && valor > 0 ? `${formatMoney(valor / n)} cada` : undefined,
        };
    });

    // ── Sem cobrança aberta: escolher o meio e emitir ──────────────────────
    if (!atual || atual.situacao === "Cancelled" || atual.situacao === "Expired" || atual.situacao === "Failed") {
        return (
            <section className="flex flex-col gap-4 rounded-xl bg-primary p-4 ring-1 ring-secondary ring-inset">
                <header className="flex flex-col gap-0.5">
                    <h3 className="text-sm font-semibold text-primary">Cobrar pelo {provedorRotulo}</h3>
                    <p className="text-xs text-tertiary">A baixa entra na OS sozinha quando o pagamento cair — ninguém precisa conferir extrato.</p>
                </header>

                {atual && (
                    <p className="rounded-lg bg-secondary px-3 py-2 text-sm text-secondary">
                        A cobrança anterior está {atual.situacaoRotulo.toLowerCase()}. Pode gerar outra.
                    </p>
                )}

                {opcoesDeMeio.length > 1 && (
                    <ChipGroup
                        aria-label="Meio de pagamento da cobrança"
                        allowEmpty={false}
                        options={opcoesDeMeio}
                        value={meio}
                        onChange={(id) => id && setMeio(id)}
                    />
                )}

                {meio === "Credit" && maxParcelas > 1 && (
                    <Select label="Parcelas" options={opcoesDeParcela} value={parcelas} onChange={(v) => setParcelas(String(v))} />
                )}

                <p className="text-xs text-tertiary">{AJUDA[meio] ?? AJUDA[ESCOLHE]}</p>

                <Button
                    size="lg"
                    iconLeading={ICONE[meio] ?? LinkExternal01}
                    className="min-h-11 w-full sm:w-auto"
                    isDisabled={!podeReceber || valor <= 0 || opcoesDeMeio.length === 0}
                    isLoading={criar.isPending}
                    onClick={() => criar.mutate()}
                >
                    Cobrar {formatMoney(valor)}
                </Button>
            </section>
        );
    }

    // ── Pago ───────────────────────────────────────────────────────────────
    if (atual.situacao === "Paid") {
        return (
            <section className="ring-success_subtle flex items-start gap-3 rounded-xl bg-success-primary p-4 ring-1 ring-inset" aria-live="polite">
                <CheckCircle className="mt-0.5 size-5 shrink-0 text-fg-success-primary" aria-hidden="true" />
                <div className="flex flex-col gap-0.5">
                    <p className="text-sm font-semibold text-primary">
                        {formatMoney(atual.valor)} confirmado
                        {atual.metodoRotulo ? ` · ${atual.metodoRotulo}` : ""}
                        {atual.parcelas > 1 ? ` em ${atual.parcelas}×` : ""}
                    </p>
                    <p className="text-xs text-tertiary">
                        Baixa automática pelo {atual.provedorRotulo}. Já está no extrato da OS.
                        {atual.valorLiquido !== null && atual.valorLiquido < atual.valor ? ` Líquido do provedor: ${formatMoney(atual.valorLiquido)}.` : ""}
                    </p>
                </div>
            </section>
        );
    }

    // ── Pendente: o artefato do meio + acompanhamento ──────────────────────
    const ehPix = atual.metodo === "Pix";

    return (
        <div className="flex flex-col gap-3">
            {ehPix ? (
                <PixCode
                    copiaECola={atual.copiaECola}
                    qrSvg={null}
                    qrPngBase64={atual.qrImagemBase64}
                    valor={atual.valor}
                    titulo={`Cobrança PIX (${atual.provedorRotulo})`}
                    hint="O cliente aponta a câmera ou copia o código."
                    rodape="A baixa entra na OS sozinha quando o PIX cair — não precisa registrar à mão."
                />
            ) : (
                <section className="flex flex-col gap-3 rounded-xl bg-primary p-4 ring-1 ring-secondary ring-inset">
                    <header className="flex flex-col gap-0.5">
                        <h3 className="text-sm font-semibold text-primary">
                            {atual.metodoRotulo ?? "Cobrança"} ({atual.provedorRotulo})
                        </h3>
                        <p className="text-xs text-tertiary">
                            {atual.metodo === "Boleto"
                                ? "Mande a linha digitável ou o boleto ao cliente. Boleto compensa em até 3 dias úteis."
                                : atual.metodo === "Credit"
                                  ? "O cliente digita o cartão na página do provedor — o sistema nunca vê o número."
                                  : "Mande o link: o cliente escolhe como pagar na página do provedor."}
                        </p>
                    </header>

                    <p className="text-display-xs font-semibold text-primary tabular-nums">
                        {formatMoney(atual.valor)}
                        {atual.parcelas > 1 && <span className="text-md font-normal text-tertiary"> em {atual.parcelas}×</span>}
                    </p>

                    {atual.copiaECola && (
                        <div className="flex flex-col gap-2">
                            <p
                                className="rounded-lg bg-secondary px-3 py-2 font-mono text-xs break-all text-tertiary select-all"
                                aria-label="Linha digitável do boleto"
                            >
                                {atual.copiaECola}
                            </p>
                            <CopyButton texto={atual.copiaECola} rotulo="Copiar linha digitável" />
                        </div>
                    )}

                    {atual.checkoutUrl && (
                        <Button
                            size="lg"
                            iconLeading={LinkExternal01}
                            href={atual.checkoutUrl}
                            target="_blank"
                            rel="noreferrer noopener"
                            className="min-h-11 w-full sm:w-auto"
                        >
                            Abrir página de pagamento
                        </Button>
                    )}
                </section>
            )}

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

/** Uma linha por meio dizendo o que vai acontecer — o balcão decide com isso, não com o nome. */
const AJUDA: Record<string, string> = {
    Pix: "Gera o QR na hora. O cliente paga do celular e a baixa entra em segundos.",
    Credit: "Gera um link do provedor. O cartão é digitado lá, nunca aqui.",
    Boleto: "Gera boleto com linha digitável. Compensa em até 3 dias úteis — não serve para entregar o carro agora.",
    [ESCOLHE]: "Gera um link e o cliente escolhe como pagar. Bom para mandar por WhatsApp.",
};
