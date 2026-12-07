// Formulário de recebimento (FIN-01), usado pelo passo Pagamento da entrega e pela aba Financeiro
// da OS. É um componente só porque é o mesmo ato: escolher a forma, conferir o valor e registrar.
//
// A forma de pagamento MUDA o formulário, e é isso que faz a tela caber no balcão:
//   PIX         → QR grande + copia-e-cola (PixCode) e campo de txid opcional
//   Dinheiro    → "recebi" e troco calculado (o troco não abate o saldo, só fica registrado)
//   Crédito     → parcelas 1–12 e taxa % da máquina, com o líquido à mostra
//   Débito      → taxa %
//   Outras      → referência (NSU, número do cheque)
//
// O valor nasce com o SALDO: no balcão o normal é quitar, e o parcial é a exceção que a pessoa
// digita. Sem isso, toda entrega começa com um campo vazio e um cálculo de cabeça.
import { useEffect, useMemo, useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { CheckCircle, CreditCard01, Wallet02 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { ChipGroup } from "@/components/shared/chip-group";
import { MoneyInput } from "@/components/shared/money-input";
import { PercentInput } from "@/components/shared/percent-input";
import { PixCode } from "@/components/shared/pix-code";
import { errorMessage } from "@/lib/api";
import type { FinanceiroDaOs } from "@/lib/api/financeiro";
import { financeiroApi, financeiroKeys } from "@/lib/api/financeiro";
import { osKeys } from "@/lib/api/os";
import type { PaymentKind, PaymentMethod } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { PAGAMENTO_FORMAS, PAGAMENTO_FORMA_LABELS, aceitaParcelamento, pedeReferencia } from "@/lib/labels/financeiro";
import { notify } from "@/lib/notify";
import { formatMoney, roundMoney } from "@/utils/money";

export interface PaymentFormProps {
    dados: FinanceiroDaOs;
    /** Chamado depois de registrar — o passo da entrega usa para liberar o avanço. */
    onRegistrado?: () => void;
    /** Esconde a seção do PIX (a aba da OS já mostra o QR no topo). */
    semPix?: boolean;
    className?: string;
}

/** Referência pedida por forma: o que a pessoa tem na mão para conciliar depois. */
const ROTULO_DA_REFERENCIA: Partial<Record<PaymentMethod, string>> = {
    Pix: "Identificador do PIX (txid)",
    Transfer: "Identificador da transferência",
    Boleto: "Nosso número do boleto",
    Check: "Número do cheque",
};

export function PaymentForm({ dados, onRegistrado, semPix, className }: PaymentFormProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();

    const [metodo, setMetodo] = useState<PaymentMethod>("Pix");
    const [valor, setValor] = useState<number | null>(dados.saldo > 0 ? dados.saldo : null);
    const [parcelas, setParcelas] = useState("1");
    const [taxa, setTaxa] = useState<number | null>(null);
    const [referencia, setReferencia] = useState("");
    const [recebido, setRecebido] = useState<number | null>(null);
    const [observacao, setObservacao] = useState("");

    // O saldo muda quando outro pagamento é registrado (ou estornado) com a tela aberta.
    useEffect(() => {
        setValor(dados.saldo > 0 ? dados.saldo : null);
        setRecebido(null);
    }, [dados.saldo]);

    // Sinal (ORC-07): enquanto o sinal não foi pago, é ELE que a oficina está cobrando, não o total.
    const tipo: PaymentKind = dados.sinalValor > 0 && (valor ?? 0) <= dados.sinalValor ? "Advance" : "Settlement";

    const troco = useMemo(() => {
        if (metodo !== "Cash" || recebido === null || valor === null) return null;
        const diferenca = roundMoney(recebido - valor);
        return diferenca > 0 ? diferenca : null;
    }, [metodo, recebido, valor]);

    const liquido = useMemo(() => {
        if (valor === null) return null;
        if (taxa === null || taxa <= 0) return valor;
        return roundMoney(valor - (valor * taxa) / 100);
    }, [valor, taxa]);

    const registrar = useMutation({
        mutationFn: () =>
            financeiroApi.registrarPagamento(dados.osId, {
                tipo,
                metodo,
                valor: valor ?? 0,
                parcelas: aceitaParcelamento(metodo) ? Number(parcelas) : 1,
                taxaPercent: taxa,
                referencia: referencia.trim() || null,
                troco,
                observacao: observacao.trim() || null,
            }),
        onSuccess: (pagamento) => {
            queryClient.invalidateQueries({ queryKey: financeiroKeys.todas(tenant?.id) });
            // A OS mudou de PaidTotal/PaymentStatus: o detalhe e a pré-conferência da entrega leem isso.
            // A OS mudou de PaidTotal/PaymentStatus: o detalhe e a pré-conferência da entrega leem isso.
            queryClient.invalidateQueries({ queryKey: osKeys.todas(tenant?.id) });
            notify.success(`${formatMoney(pagamento.valor)} registrado`, `${pagamento.metodoRotulo} · OS #${dados.numero}`);
            setReferencia("");
            setObservacao("");
            setRecebido(null);
            onRegistrado?.();
        },
        onError: (e) => notify.warning("Não deu para registrar o pagamento", errorMessage(e)),
    });

    const valorInvalido = valor === null || valor <= 0;
    const trocoInsuficiente = metodo === "Cash" && recebido !== null && valor !== null && recebido < valor;
    const podeRegistrar = dados.podeReceber && !valorInvalido && !trocoInsuficiente;

    const opcoesDeParcela = useMemo(
        () =>
            Array.from({ length: dados.maxParcelasCartao }, (_, i) => {
                const n = i + 1;
                const porParcela = valor !== null && valor > 0 ? roundMoney(valor / n) : null;
                return {
                    id: String(n),
                    label: n === 1 ? "À vista" : `${n}×`,
                    supportingText: porParcela !== null && n > 1 ? `${formatMoney(porParcela)} cada` : undefined,
                };
            }),
        [dados.maxParcelasCartao, valor],
    );

    return (
        <div className={className}>
            <div className="flex flex-col gap-4">
                <ChipGroup
                    aria-label="Forma de pagamento"
                    allowEmpty={false}
                    options={PAGAMENTO_FORMAS.map((m) => ({ id: m, label: PAGAMENTO_FORMA_LABELS[m] }))}
                    value={metodo}
                    onChange={(id) => id && setMetodo(id as PaymentMethod)}
                />

                {metodo === "Pix" && !semPix && (
                    <PixCode
                        copiaECola={dados.pixCopiaECola}
                        qrSvg={dados.pixQrSvg}
                        valor={dados.saldo}
                        hint="O cliente aponta a câmera ou copia o código. Depois de cair, registre o pagamento aqui."
                    />
                )}

                <div className="grid gap-4 sm:grid-cols-2">
                    <MoneyInput
                        label={tipo === "Advance" ? "Valor do sinal" : "Valor recebido"}
                        value={valor}
                        onChange={setValor}
                        isRequired
                        isInvalid={valorInvalido}
                        hint={
                            dados.saldo > 0
                                ? `Saldo em aberto: ${formatMoney(dados.saldo)}${dados.sinalValor > 0 ? ` · sinal de ${formatMoney(dados.sinalValor)}` : ""}`
                                : "Esta OS já está quitada."
                        }
                    />

                    {metodo === "Cash" && (
                        <MoneyInput
                            label="Quanto o cliente entregou"
                            value={recebido}
                            onChange={setRecebido}
                            isInvalid={trocoInsuficiente}
                            hint={
                                trocoInsuficiente
                                    ? "Menor que o valor a receber."
                                    : troco !== null
                                      ? `Troco: ${formatMoney(troco)}`
                                      : "Opcional — só para calcular o troco."
                            }
                        />
                    )}

                    {aceitaParcelamento(metodo) && <Select label="Parcelas" options={opcoesDeParcela} value={parcelas} onChange={setParcelas} />}

                    {(metodo === "Credit" || metodo === "Debit") && (
                        <PercentInput
                            label="Taxa da máquina"
                            value={taxa}
                            onChange={setTaxa}
                            hint={liquido !== null && taxa ? `Líquido: ${formatMoney(liquido)}` : "Opcional — não muda o saldo da OS."}
                        />
                    )}

                    {pedeReferencia(metodo) && (
                        <Input
                            label={ROTULO_DA_REFERENCIA[metodo] ?? "Referência"}
                            value={referencia}
                            onChange={setReferencia}
                            placeholder="Opcional"
                            maxLength={80}
                        />
                    )}
                </div>

                <Input label="Observação" value={observacao} onChange={setObservacao} placeholder="Opcional — fica no histórico da OS" maxLength={500} />

                <div className="flex flex-col gap-2 sm:flex-row sm:items-center sm:justify-between">
                    <p className="text-sm text-tertiary">
                        {tipo === "Advance" ? "Entra como sinal" : "Entra como pagamento"} ·{" "}
                        {valor !== null && valor > 0 ? `saldo depois: ${formatMoney(roundMoney(Math.max(0, dados.saldo - valor)))}` : "—"}
                    </p>
                    <Button
                        size="lg"
                        className="min-h-11 sm:w-auto"
                        iconLeading={metodo === "Cash" ? Wallet02 : metodo === "Credit" || metodo === "Debit" ? CreditCard01 : CheckCircle}
                        isDisabled={!podeRegistrar}
                        isLoading={registrar.isPending}
                        onClick={() => registrar.mutate()}
                    >
                        Registrar pagamento
                    </Button>
                </div>

                {!dados.podeReceber && (
                    <p className="rounded-xl bg-secondary p-3 text-sm text-secondary">
                        Seu perfil não registra pagamento. Chame a Recepção, o Financeiro ou a gerência.
                    </p>
                )}
            </div>
        </div>
    );
}
