// Baixa de parcela (FIN-03), usada por /financeiro/receber.
//
// A quitação é um PAGAMENTO como qualquer outro: entra no resumo do dia, gera recibo e avisa o
// cliente (`payment.received`). Por isso a gaveta pede forma e referência, e não só "quitar".
//
// O valor nasce com o SALDO da parcela e aceita menos (o cliente pagou metade do que devia). Nunca
// mais: receber acima do saldo da parcela é pagamento da OS, não baixa desta parcela — e o servidor
// recusa com a mesma explicação.
import { useEffect, useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Wallet02 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { ChipGroup } from "@/components/shared/chip-group";
import { MoneyInput } from "@/components/shared/money-input";
import { errorMessage } from "@/lib/api";
import type { ParcelaItem } from "@/lib/api/financeiro";
import { financeiroApi, financeiroKeys } from "@/lib/api/financeiro";
import { osKeys } from "@/lib/api/os";
import type { PaymentMethod } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { PAGAMENTO_FORMAS, PAGAMENTO_FORMA_LABELS, dataDeVencimento, pedeReferencia } from "@/lib/labels/financeiro";
import { notify } from "@/lib/notify";
import { formatMoney } from "@/utils/money";

export interface QuitarSheetProps {
    parcela: ParcelaItem | null;
    open: boolean;
    onClose: () => void;
}

export function QuitarSheet({ parcela, open, onClose }: QuitarSheetProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();

    const [metodo, setMetodo] = useState<PaymentMethod>("Pix");
    const [valor, setValor] = useState<number | null>(null);
    const [referencia, setReferencia] = useState("");

    // Abrir a gaveta para OUTRA parcela recomeça: valor é sempre o saldo daquela parcela.
    useEffect(() => {
        if (!open || !parcela) return;
        setMetodo("Pix");
        setValor(parcela.saldo > 0 ? parcela.saldo : null);
        setReferencia("");
    }, [open, parcela]);

    const quitar = useMutation({
        mutationFn: () =>
            financeiroApi.quitar(parcela!.id, {
                metodo,
                valor,
                referencia: referencia.trim() || null,
                rowVersion: parcela!.rowVersion,
            }),
        onSuccess: (atualizada) => {
            queryClient.invalidateQueries({ queryKey: financeiroKeys.todas(tenant?.id) });
            // A OS mudou de PaidTotal/PaymentStatus: o detalhe e a pré-conferência da entrega leem isso.
            queryClient.invalidateQueries({ queryKey: osKeys.todas(tenant?.id) });
            notify.success(
                atualizada.saldo > 0 ? "Pagamento parcial registrado" : "Parcela quitada",
                atualizada.saldo > 0 ? `Ainda faltam ${formatMoney(atualizada.saldo)}.` : `${atualizada.cliente} recebeu o recibo.`,
            );
            onClose();
        },
        onError: (e) => notify.warning("Não deu para quitar", errorMessage(e)),
    });

    const acimaDoSaldo = !!parcela && valor !== null && valor > parcela.saldo;
    const valorInvalido = valor === null || valor <= 0 || acimaDoSaldo;

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            isDismissable={!quitar.isPending}
            title="Quitar parcela"
            description={
                parcela
                    ? `${parcela.cliente} · ${parcela.rotulo} · vence ${dataDeVencimento(parcela.vencimento)} · saldo ${formatMoney(parcela.saldo)}`
                    : undefined
            }
            footer={
                <div className="flex flex-col gap-2 sm:flex-row sm:justify-end">
                    <Button size="lg" color="secondary" className="min-h-11" onClick={onClose} isDisabled={quitar.isPending}>
                        Voltar
                    </Button>
                    <Button
                        size="lg"
                        className="min-h-11"
                        iconLeading={Wallet02}
                        isDisabled={valorInvalido}
                        isLoading={quitar.isPending}
                        onClick={() => quitar.mutate()}
                    >
                        Registrar recebimento
                    </Button>
                </div>
            }
        >
            <div className="flex flex-col gap-4">
                <ChipGroup
                    aria-label="Forma de pagamento"
                    allowEmpty={false}
                    options={PAGAMENTO_FORMAS.map((m) => ({ id: m, label: PAGAMENTO_FORMA_LABELS[m] }))}
                    value={metodo}
                    onChange={(id) => id && setMetodo(id as PaymentMethod)}
                />

                <MoneyInput
                    label="Valor recebido"
                    value={valor}
                    onChange={setValor}
                    isRequired
                    isInvalid={valorInvalido}
                    hint={
                        acimaDoSaldo
                            ? "Maior que o saldo da parcela. Para receber mais, use o pagamento da OS."
                            : "Aceita menos que o saldo: a parcela continua aberta pela diferença."
                    }
                />

                {pedeReferencia(metodo) && (
                    <Input label="Referência" value={referencia} onChange={setReferencia} placeholder="Opcional — txid, NSU, número do cheque" maxLength={80} />
                )}
            </div>
        </BottomSheet>
    );
}
