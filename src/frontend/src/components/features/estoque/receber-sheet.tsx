// Conferência de chegada (API §17; EST-03) — a operação mais importante do módulo em termos de
// dinheiro, e a tela foi desenhada em volta disso:
//
//   1. **Cada linha começa com o PENDENTE, não com o pedido.** No recebimento parcial que vem
//      depois, "chegou tudo" significa "chegou o que faltava" — preencher com a quantidade original
//      receberia em dobro.
//   2. **Custo unitário editável por linha, pré-preenchido com o do pedido.** É o número da NOTA que
//      entra no custo médio ponderado da peça; o fornecedor cobra o que cobra. Deixar o custo do
//      pedido quando a nota veio diferente é o jeito silencioso de contaminar margem e comissão por
//      meses.
//   3. **A tela avisa quando a linha destrava uma OS.** O item ligado a pedido de peça do pátio, ao
//      chegar INTEIRO, dá baixa e aplica T25 — a OS sai de "aguardando peças" e o mecânico é
//      avisado. Receber metade não destrava nada, e isso é dito antes de salvar.
import { useEffect, useMemo, useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { CheckCircle, PackageCheck } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { MoneyInput } from "@/components/shared/money-input";
import { QuantityStepper } from "@/components/shared/quantity-stepper";
import { errorMessage } from "@/lib/api";
import type { CompraItem } from "@/lib/api/estoque";
import { estoqueApi, estoqueKeys } from "@/lib/api/estoque";
import { useAuth } from "@/lib/auth";
import { MAX_MOTIVO_DE_MOVIMENTO, quantidadeDePeca } from "@/lib/labels/estoque";
import { notify } from "@/lib/notify";
import { formatMoney } from "@/utils/money";

export interface ReceberSheetProps {
    open: boolean;
    onClose: () => void;
    compra: CompraItem | null;
}

interface Conferencia {
    quantidade: number;
    custo: number | null;
}

export function ReceberSheet({ open, onClose, compra }: ReceberSheetProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();
    const [conferencias, setConferencias] = useState<Record<string, Conferencia>>({});
    const [nota, setNota] = useState("");

    // Abre com o PENDENTE de cada linha: no parcial seguinte, "chegou tudo" é o que faltava.
    useEffect(() => {
        if (!open || !compra) return;
        setNota("");
        setConferencias(
            Object.fromEntries(compra.itens.map((i) => [i.id, { quantidade: i.pendente, custo: i.custoUnitario }])),
        );
    }, [open, compra]);

    const itens = compra?.itens ?? [];

    function alterar(id: string, patch: Partial<Conferencia>) {
        setConferencias((atual) => ({ ...atual, [id]: { ...atual[id], ...patch } }));
    }

    const aReceber = itens.filter((i) => (conferencias[i.id]?.quantidade ?? 0) > 0);

    const totalRecebido = useMemo(
        () => aReceber.reduce((soma, i) => soma + (conferencias[i.id]?.quantidade ?? 0) * (conferencias[i.id]?.custo ?? 0), 0),
        [aReceber, conferencias],
    );

    /** Linhas que destravam OS: ligadas a pedido do pátio e que ficam INTEIRAS com esta chegada. */
    const destravam = aReceber.filter(
        (i) => i.pedidoPecaId !== null && i.recebida + (conferencias[i.id]?.quantidade ?? 0) >= i.quantidade,
    );

    const salvar = useMutation({
        mutationFn: () =>
            estoqueApi.receberCompra(compra!.id, {
                itens: aReceber.map((i) => ({
                    itemId: i.id,
                    quantidadeRecebida: conferencias[i.id].quantidade,
                    custoUnitario: conferencias[i.id].custo,
                })),
                nota: nota.trim() || null,
            }),
        onSuccess: (r) => {
            queryClient.invalidateQueries({ queryKey: estoqueKeys.todas(tenant?.id) });
            onClose();
            const partes = [
                `${r.movimentos.length} entrada(s) no estoque`,
                r.pedidosDestravados > 0
                    ? `${r.pedidosDestravados} OS destravada(s)`
                    : null,
            ].filter(Boolean);
            notify.success(`Pedido #${r.compra.numero} · ${r.compra.statusRotulo}`, partes.join(" · "));
        },
        onError: (e) => notify.warning("Não deu para registrar a chegada", errorMessage(e)),
    });

    if (!compra) return null;

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            size="tall"
            title={`Receber pedido #${compra.numero}`}
            description={`${compra.fornecedor} · ${compra.previsaoRotulo}`}
            footer={
                <div className="flex flex-col gap-2">
                    <p className="text-sm text-secondary">
                        {aReceber.length} item(ns) · <strong className="text-primary tabular-nums">{formatMoney(totalRecebido)}</strong>
                        {destravam.length > 0 && ` · destrava ${destravam.length} OS`}
                    </p>
                    <div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
                        <Button size="lg" color="secondary" className="min-h-11" onClick={onClose}>
                            Cancelar
                        </Button>
                        <Button
                            size="lg"
                            color="primary"
                            className="min-h-11"
                            iconLeading={PackageCheck}
                            isDisabled={aReceber.length === 0}
                            isLoading={salvar.isPending}
                            showTextWhileLoading
                            onClick={() => salvar.mutate()}
                        >
                            Registrar chegada
                        </Button>
                    </div>
                </div>
            }
        >
            <div className="flex flex-col gap-4">
                <p className="rounded-xl bg-secondary p-3 text-sm text-secondary">
                    Confira o que chegou e o preço da nota. O custo informado aqui é o que entra no custo médio da peça.
                </p>

                <ul className="flex flex-col gap-3">
                    {itens.map((item) => {
                        const conferencia = conferencias[item.id] ?? { quantidade: 0, custo: item.custoUnitario };
                        const ficaInteiro = item.recebida + conferencia.quantidade >= item.quantidade;
                        const custoDiferente = conferencia.custo !== null && conferencia.custo !== item.custoUnitario;

                        return (
                            <li key={item.id} className="flex flex-col gap-3 rounded-xl p-3 ring-1 ring-secondary ring-inset">
                                <div className="flex items-start justify-between gap-3">
                                    <div className="flex min-w-0 flex-col">
                                        <span className="font-medium text-primary">{item.descricao}</span>
                                        <span className="text-xs text-quaternary">
                                            pedido {quantidadeDePeca(item.quantidade, item.unidade)}
                                            {item.recebida > 0 ? ` · já chegou ${quantidadeDePeca(item.recebida)}` : ""}
                                            {item.pecaId === null ? " · fora do catálogo" : ""}
                                        </span>
                                    </div>
                                    {item.recebido ? (
                                        <Badge type="pill-color" color="success" size="sm">
                                            Completo
                                        </Badge>
                                    ) : (
                                        <Badge type="pill-color" color="warning" size="sm">
                                            falta {quantidadeDePeca(item.pendente, item.unidade)}
                                        </Badge>
                                    )}
                                </div>

                                <div className="flex flex-col gap-3 sm:flex-row">
                                    <QuantityStepper
                                        label={`Chegou${item.unidade ? ` (${item.unidade})` : ""}`}
                                        value={conferencia.quantidade}
                                        onChange={(v) => alterar(item.id, { quantidade: v })}
                                        min={0}
                                        decimals={3}
                                        unit={item.unidade}
                                        className="sm:w-48"
                                    />
                                    <MoneyInput
                                        label="Custo unitário da nota"
                                        value={conferencia.custo}
                                        onChange={(v) => alterar(item.id, { custo: v })}
                                        hint={custoDiferente ? `Pedido: ${formatMoney(item.custoUnitario)}` : undefined}
                                        className="sm:flex-1"
                                    />
                                </div>

                                {item.pedidoPecaId !== null && conferencia.quantidade > 0 && (
                                    <p
                                        className={
                                            ficaInteiro
                                                ? "flex items-center gap-1.5 text-sm text-success-primary"
                                                : "text-sm text-warning-primary"
                                        }
                                    >
                                        {ficaInteiro ? (
                                            <>
                                                <CheckCircle className="size-4 shrink-0" />
                                                Vai direto para o mecânico: a OS sai de "aguardando peças".
                                            </>
                                        ) : (
                                            "Chegando em parte, a OS continua aguardando peças — o serviço não executa com metade da peça."
                                        )}
                                    </p>
                                )}
                            </li>
                        );
                    })}
                </ul>

                <div className="flex flex-col gap-1.5">
                    <label htmlFor="nota-do-recebimento" className="text-sm font-medium text-secondary">
                        Observação da chegada
                    </label>
                    <textarea
                        id="nota-do-recebimento"
                        value={nota}
                        onChange={(e) => setNota(e.target.value)}
                        rows={2}
                        maxLength={MAX_MOTIVO_DE_MOVIMENTO}
                        placeholder="Ex.: nota 4567, uma caixa veio amassada"
                        className="w-full rounded-lg bg-primary px-3.5 py-2.5 text-md text-primary shadow-xs ring-1 ring-primary outline-focus-ring ring-inset placeholder:text-placeholder focus:ring-2 focus:ring-brand"
                    />
                    <p className="text-xs text-tertiary">Vai como recado no pedido de peça do pátio, quando houver.</p>
                </div>
            </div>
        </BottomSheet>
    );
}
