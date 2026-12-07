// "Pagar depois" (FIN-02): a única porta que deixa um carro sair sem pagamento, e por isso a que
// pede mais clareza na tela.
//
// Três coisas são explícitas de propósito:
//   1. QUEM autoriza — só Gerente, Dono ou Financeiro (RN-26); sem o papel o botão nem aparece, e o
//      servidor recusa de qualquer forma;
//   2. QUANTO e QUANDO — a prévia mostra as parcelas com valor e vencimento ANTES de salvar, com a
//      mesma conta do backend (`dividirEmParcelas`), então o que está na tela é o que vai ser gravado;
//   3. o que ACONTECE depois — o cliente recebe uma mensagem com o combinado (`payment.pending`) e a
//      cobrança automática começa 3 dias após o vencimento.
import { useEffect, useMemo, useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { CalendarCheck01 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { errorMessage } from "@/lib/api";
import type { FinanceiroDaOs } from "@/lib/api/financeiro";
import { financeiroApi, financeiroKeys } from "@/lib/api/financeiro";
import { osKeys } from "@/lib/api/os";
import { useAuth } from "@/lib/auth";
import { DIAS_PADRAO_DO_VENCIMENTO, MAX_PARCELAS_DO_ACORDO, dataDeVencimento, dividirEmParcelas, hojeMaisDias } from "@/lib/labels/financeiro";
import { notify } from "@/lib/notify";
import { formatMoney } from "@/utils/money";

export interface PagarDepoisSheetProps {
    dados: FinanceiroDaOs;
    open: boolean;
    onClose: () => void;
    /** Chamado quando o acordo foi criado (o passo da entrega libera o avanço). */
    onCombinado?: () => void;
}

/** Opções de parcelamento do acordo. Mais de 6 é raro em oficina, mas o teto é 24 (como no backend). */
const PARCELAS = [1, 2, 3, 4, 5, 6, 10, 12];

export function PagarDepoisSheet({ dados, open, onClose, onCombinado }: PagarDepoisSheetProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();

    const [quantidade, setQuantidade] = useState("1");
    const [vencimento, setVencimento] = useState(() => hojeMaisDias(DIAS_PADRAO_DO_VENCIMENTO));
    const [observacao, setObservacao] = useState("");

    // Reabrir a gaveta recomeça do padrão: um acordo anterior abandonado não deve sugerir nada.
    useEffect(() => {
        if (!open) return;
        setQuantidade("1");
        setVencimento(hojeMaisDias(DIAS_PADRAO_DO_VENCIMENTO));
        setObservacao("");
    }, [open]);

    const previa = useMemo(
        () => (dados.saldo > 0 ? dividirEmParcelas(dados.saldo, Number(quantidade), vencimento) : []),
        [dados.saldo, quantidade, vencimento],
    );

    const combinar = useMutation({
        mutationFn: () =>
            financeiroApi.pagarDepois(dados.osId, {
                quantidade: Number(quantidade),
                primeiroVencimento: vencimento,
                observacao: observacao.trim() || null,
            }),
        onSuccess: (parcelas) => {
            queryClient.invalidateQueries({ queryKey: financeiroKeys.todas(tenant?.id) });
            // A OS mudou de PaidTotal/PaymentStatus: o detalhe e a pré-conferência da entrega leem isso.
            queryClient.invalidateQueries({ queryKey: osKeys.todas(tenant?.id) });
            notify.success(
                parcelas.length === 1 ? "Pagamento combinado" : `${parcelas.length} parcelas combinadas`,
                `Primeiro vencimento em ${dataDeVencimento(parcelas[0]?.vencimento)}. O cliente foi avisado.`,
            );
            onClose();
            onCombinado?.();
        },
        onError: (e) => notify.warning("Não deu para combinar o pagamento", errorMessage(e)),
    });

    const vencimentoValido = /^\d{4}-\d{2}-\d{2}$/.test(vencimento);
    const vencidoNaCriacao = vencimentoValido && vencimento < hojeMaisDias(0);

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            isDismissable={!combinar.isPending}
            title="Pagar depois"
            description={`Saldo de ${formatMoney(dados.saldo)} da OS #${dados.numero}. Você assume a liberação do veículo sem receber.`}
            footer={
                <div className="flex flex-col gap-2 sm:flex-row sm:justify-end">
                    <Button size="lg" color="secondary" className="min-h-11" onClick={onClose} isDisabled={combinar.isPending}>
                        Voltar
                    </Button>
                    <Button
                        size="lg"
                        className="min-h-11"
                        iconLeading={CalendarCheck01}
                        isDisabled={!vencimentoValido || dados.saldo <= 0 || !dados.podePagarDepois}
                        isLoading={combinar.isPending}
                        onClick={() => combinar.mutate()}
                    >
                        Confirmar combinado
                    </Button>
                </div>
            }
        >
            <div className="flex flex-col gap-4">
                {!dados.podePagarDepois && (
                    <p className="rounded-xl bg-warning-primary p-3 text-sm text-warning-primary">
                        Só Gerente, Dono ou Financeiro pode autorizar a saída sem pagamento. Chame quem pode.
                    </p>
                )}

                <div className="grid gap-4 sm:grid-cols-2">
                    <Select
                        label="Em quantas vezes"
                        options={PARCELAS.filter((n) => n <= MAX_PARCELAS_DO_ACORDO).map((n) => ({
                            id: String(n),
                            label: n === 1 ? "Uma vez" : `${n} parcelas`,
                        }))}
                        value={quantidade}
                        onChange={setQuantidade}
                    />
                    <Input
                        label="Primeiro vencimento"
                        type="date"
                        value={vencimento}
                        onChange={setVencimento}
                        isInvalid={!vencimentoValido}
                        hint={vencidoNaCriacao ? "Esta data já passou: a parcela nasce vencida." : "As demais caem de mês em mês."}
                    />
                </div>

                <Input
                    label="Combinado"
                    value={observacao}
                    onChange={setObservacao}
                    placeholder='Ex.: "Cliente antigo, traz o dinheiro na sexta"'
                    maxLength={500}
                />

                {previa.length > 0 && (
                    <section className="flex flex-col gap-2 rounded-xl bg-secondary p-3">
                        <h4 className="text-xs font-semibold tracking-wide text-tertiary uppercase">Parcelas que vão ser criadas</h4>
                        <ul className="flex flex-col divide-y divide-secondary">
                            {previa.map((p, i) => (
                                <li key={p.vencimento + i} className="flex items-center justify-between gap-3 py-2 text-sm">
                                    <span className="text-secondary">
                                        {previa.length > 1 ? `${i + 1} de ${previa.length}` : "Parcela única"} · {dataDeVencimento(p.vencimento)}
                                    </span>
                                    <span className="font-medium text-primary tabular-nums">{formatMoney(p.valor)}</span>
                                </li>
                            ))}
                        </ul>
                        <p className="text-xs text-quaternary">
                            O cliente recebe uma mensagem com o combinado e o PIX. A cobrança amigável sai 3 e 10 dias depois do vencimento, no máximo duas
                            vezes.
                        </p>
                    </section>
                )}
            </div>
        </BottomSheet>
    );
}
