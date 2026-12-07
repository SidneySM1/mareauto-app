// Lançamento manual de movimento (API §17; EST-01). Gaveta e não página: é uma operação de três
// campos que acontece no meio de outra coisa.
//
// Três decisões de formulário:
//
//   1. **Motivo é obrigatório** — o servidor recusa sem ele. Não é burocracia: é o que explica a
//      diferença na conferência de amanhã, quando ninguém lembra por que o saldo mudou.
//   2. **Custo unitário só aparece na Entrada**, porque só a entrada mexe no custo médio ponderado.
//      Pedir custo na baixa sugeriria que ele muda alguma coisa — e um número digitado ali
//      contaminaria preço de peça e comissão sem ninguém perceber.
//   3. **No Ajuste o campo é o SALDO CONTADO, não o delta.** Ninguém conta "menos três"; conta "tem
//      sete". A tela faz a subtração e mostra o delta antes de salvar, que é a conta que o servidor
//      vai gravar.
import { useEffect, useMemo, useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Select } from "@/components/base/select/select";
import { Button } from "@/components/base/buttons/button";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { MoneyInput } from "@/components/shared/money-input";
import { QuantityStepper } from "@/components/shared/quantity-stepper";
import { errorMessage } from "@/lib/api";
import type { SaldoItem } from "@/lib/api/estoque";
import { estoqueApi, estoqueKeys } from "@/lib/api/estoque";
import type { StockMovementType } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import {
    MAX_MOTIVO_DE_MOVIMENTO,
    MOVIMENTO_TIPOS_MANUAIS,
    MOVIMENTO_TIPO_HINTS,
    MOVIMENTO_TIPO_LABELS,
    quantidadeDePeca,
} from "@/lib/labels/estoque";
import { notify } from "@/lib/notify";

export interface MovimentoSheetProps {
    open: boolean;
    onClose: () => void;
    /** Peça escolhida na aba Saldos; a gaveta não busca peça (quem escolhe é a lista). */
    peca: SaldoItem | null;
}

const TIPOS = MOVIMENTO_TIPOS_MANUAIS.map((t) => ({ id: t, label: MOVIMENTO_TIPO_LABELS[t] }));

export function MovimentoSheet({ open, onClose, peca }: MovimentoSheetProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();

    const [tipo, setTipo] = useState<StockMovementType>("In");
    const [quantidade, setQuantidade] = useState(1);
    const [contado, setContado] = useState(0);
    const [custo, setCusto] = useState<number | null>(null);
    const [motivo, setMotivo] = useState("");

    // Reabrir a gaveta começa de novo: lançamento anterior preenchido é como se assina o errado.
    useEffect(() => {
        if (!open) return;
        setTipo("In");
        setQuantidade(1);
        setContado(peca?.saldo ?? 0);
        setCusto(peca?.custoMedio ?? null);
        setMotivo("");
    }, [open, peca]);

    const ajuste = tipo === "Adjustment";
    const entrada = tipo === "In";

    // No ajuste o que vai para o servidor é o DELTA (contado − saldo do sistema).
    const delta = useMemo(() => Math.round(((contado ?? 0) - (peca?.saldo ?? 0)) * 1000) / 1000, [contado, peca]);

    const saldoDepois = useMemo(() => {
        if (!peca) return 0;
        if (ajuste) return contado;
        const sinal = tipo === "Out" ? -1 : 1;
        return Math.round((peca.saldo + sinal * quantidade) * 1000) / 1000;
    }, [peca, ajuste, contado, tipo, quantidade]);

    const motivoCurto = motivo.trim().length === 0;
    const semEfeito = ajuste ? delta === 0 : quantidade <= 0;
    const insuficiente = !!peca && saldoDepois < 0;
    const abaixoDoReservado = !!peca && saldoDepois < peca.reservado;

    const salvar = useMutation({
        mutationFn: () =>
            estoqueApi.movimentar({
                pecaId: peca!.pecaId,
                tipo,
                quantidade: ajuste ? delta : quantidade,
                motivo: motivo.trim(),
                custoUnitario: entrada ? custo : null,
            }),
        onSuccess: (r) => {
            queryClient.invalidateQueries({ queryKey: estoqueKeys.todas(tenant?.id) });
            onClose();
            if (r.abaixoDoMinimo) {
                notify.warning(
                    "Movimento lançado · peça abaixo do mínimo",
                    `${r.saldo.nome} ficou com ${quantidadeDePeca(r.saldo.disponivel, r.saldo.unidade)} disponível.`,
                );
            } else {
                notify.success("Movimento lançado", `${r.saldo.nome}: saldo de ${r.saldo.saldoRotulo}.`);
            }
        },
        onError: (e) => notify.warning("Não deu para lançar", errorMessage(e)),
    });

    if (!peca) return null;

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            title="Movimentar estoque"
            description={`${peca.nome} · ${peca.sku}`}
            footer={
                <div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
                    <Button size="lg" color="secondary" className="min-h-11" onClick={onClose}>
                        Cancelar
                    </Button>
                    <Button
                        size="lg"
                        color="primary"
                        className="min-h-11"
                        isDisabled={motivoCurto || semEfeito || insuficiente || abaixoDoReservado}
                        isLoading={salvar.isPending}
                        showTextWhileLoading
                        onClick={() => salvar.mutate()}
                    >
                        Lançar movimento
                    </Button>
                </div>
            }
        >
            <div className="flex flex-col gap-4">
                <dl className="grid grid-cols-3 gap-3 rounded-xl bg-secondary p-3 text-center">
                    <div>
                        <dt className="text-xs text-tertiary">Saldo</dt>
                        <dd className="font-semibold text-primary tabular-nums">{quantidadeDePeca(peca.saldo, peca.unidade)}</dd>
                    </div>
                    <div>
                        <dt className="text-xs text-tertiary">Reservado</dt>
                        <dd className="font-semibold text-primary tabular-nums">{quantidadeDePeca(peca.reservado)}</dd>
                    </div>
                    <div>
                        <dt className="text-xs text-tertiary">Disponível</dt>
                        <dd className="font-semibold text-primary tabular-nums">{quantidadeDePeca(peca.disponivel)}</dd>
                    </div>
                </dl>

                <Select
                    label="Tipo de movimento"
                    options={TIPOS}
                    value={tipo}
                    onChange={(v) => setTipo(v as StockMovementType)}
                    hint={MOVIMENTO_TIPO_HINTS[tipo]}
                    isRequired
                />

                {ajuste ? (
                    <div className="flex flex-col gap-2">
                        <QuantityStepper
                            label={`Saldo contado na prateleira (${peca.unidade})`}
                            value={contado}
                            onChange={setContado}
                            min={0}
                            decimals={3}
                            unit={peca.unidade}
                        />
                        <p className="text-sm text-tertiary">
                            {delta === 0
                                ? "A contagem bate com o sistema: nenhum ajuste será lançado."
                                : `Ajuste de ${delta > 0 ? "+" : "−"}${quantidadeDePeca(Math.abs(delta), peca.unidade)}.`}
                        </p>
                    </div>
                ) : (
                    <QuantityStepper
                        label={`Quantidade (${peca.unidade})`}
                        value={quantidade}
                        onChange={setQuantidade}
                        min={0}
                        decimals={3}
                        unit={peca.unidade}
                    />
                )}

                {entrada && (
                    <MoneyInput
                        label="Custo unitário da nota"
                        value={custo}
                        onChange={setCusto}
                        hint="É este número que entra no custo médio ponderado. Em branco, o custo médio fica como está."
                    />
                )}

                {/* Textarea cru com as classes padrão (não há componente TextArea na base). */}
                <div className="flex flex-col gap-1.5">
                    <label htmlFor="motivo-do-movimento" className="text-sm font-medium text-secondary">
                        Motivo <span className="text-brand-tertiary">*</span>
                    </label>
                    <textarea
                        id="motivo-do-movimento"
                        value={motivo}
                        onChange={(e) => setMotivo(e.target.value)}
                        rows={2}
                        maxLength={MAX_MOTIVO_DE_MOVIMENTO}
                        placeholder="Ex.: chegou da Auto Peças Maré, nota 1234"
                        className="w-full rounded-lg bg-primary px-3.5 py-2.5 text-md text-primary shadow-xs ring-1 ring-primary outline-focus-ring ring-inset placeholder:text-placeholder focus:ring-2 focus:ring-brand"
                    />
                    <p className="text-xs text-tertiary">
                        {motivo.length}/{MAX_MOTIVO_DE_MOVIMENTO} · explica a diferença na conferência de amanhã
                    </p>
                </div>

                <p className="rounded-xl bg-secondary p-3 text-sm text-secondary">
                    Saldo depois: <strong className="text-primary tabular-nums">{quantidadeDePeca(saldoDepois, peca.unidade)}</strong>
                </p>

                {insuficiente && (
                    <p className="rounded-xl bg-error-primary p-3 text-sm text-error-primary">
                        Saldo insuficiente: há {quantidadeDePeca(peca.saldo, peca.unidade)} no estoque. Lance a entrada da peça antes de dar baixa.
                    </p>
                )}

                {!insuficiente && abaixoDoReservado && (
                    <p className="rounded-xl bg-error-primary p-3 text-sm text-error-primary">
                        {quantidadeDePeca(peca.reservado, peca.unidade)} está reservado para OS aberta. Libere ou entregue os pedidos de peça antes
                        de baixar o saldo abaixo disso.
                    </p>
                )}
            </div>
        </BottomSheet>
    );
}
