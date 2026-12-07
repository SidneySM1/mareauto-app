// Contagem de inventário (API §17; EST-05). Gaveta com a lista das peças a contar e um campo por
// peça: é exatamente a prancheta que o estoquista leva para a prateleira.
//
// Duas decisões que vêm do balcão:
//
//   1. **Só vai o que tem diferença.** A tela mostra o delta de cada linha e manda apenas as peças
//      conferidas; o servidor ignora quem bate. Inventário que lança ajuste zero polui o extrato e
//      esconde o que mudou de verdade.
//   2. **A prévia mostra a diferença ANTES de salvar**, com o total de linhas afetadas. Contagem é
//      operação que mexe em dinheiro (o valor em estoque muda na hora) e que não se desfaz: se
//      alguém digitou 7 onde era 70, o lugar de perceber é aqui.
import { useEffect, useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ClipboardCheck, SearchLg } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { EmptyState } from "@/components/shared/empty-state";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { errorMessage } from "@/lib/api";
import type { SaldoItem } from "@/lib/api/estoque";
import { estoqueApi, estoqueKeys } from "@/lib/api/estoque";
import { useAuth } from "@/lib/auth";
import { MAX_MOTIVO_DE_MOVIMENTO, quantidadeDePeca } from "@/lib/labels/estoque";
import { notify } from "@/lib/notify";
import { cx } from "@/utils/cx";

export interface InventarioSheetProps {
    open: boolean;
    onClose: () => void;
    /** Peça pré-selecionada (contagem de uma peça só, a partir do menu da linha). */
    peca?: SaldoItem | null;
}

/** Quantas peças a contagem carrega de uma vez. Acima disso é inventário geral, não de gaveta. */
const LIMITE = 50;

export function InventarioSheet({ open, onClose, peca }: InventarioSheetProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();
    const [busca, setBusca] = useState("");
    const [contagens, setContagens] = useState<Record<string, number>>({});
    const [motivo, setMotivo] = useState("");

    const filtro = useMemo(() => ({ q: busca.trim() || undefined, pageSize: LIMITE }), [busca]);

    const lista = useQuery({
        queryKey: estoqueKeys.saldos(tenant?.id, filtro),
        queryFn: () => estoqueApi.saldos(filtro),
        enabled: open && !peca,
    });

    // Com peça pré-selecionada a gaveta não consulta nada: a linha já veio da tabela.
    const itens = peca ? [peca] : (lista.data?.items ?? []);

    useEffect(() => {
        if (!open) return;
        setBusca("");
        setMotivo("");
        setContagens({});
    }, [open, peca]);

    function contar(pecaId: string, valor: string) {
        const numero = Number(valor.replace(",", "."));
        setContagens((atual) => {
            if (valor.trim() === "" || Number.isNaN(numero) || numero < 0) {
                const { [pecaId]: _, ...resto } = atual;
                return resto;
            }
            return { ...atual, [pecaId]: numero };
        });
    }

    const conferidas = itens.filter((i) => contagens[i.pecaId] !== undefined);
    const comDiferenca = conferidas.filter((i) => Math.abs(contagens[i.pecaId] - i.saldo) > 0.0001);

    const salvar = useMutation({
        mutationFn: () =>
            estoqueApi.inventariar({
                contagens: conferidas.map((i) => ({ pecaId: i.pecaId, contado: contagens[i.pecaId] })),
                motivo: motivo.trim() || null,
            }),
        onSuccess: (r) => {
            queryClient.invalidateQueries({ queryKey: estoqueKeys.todas(tenant?.id) });
            onClose();
            if (r.ajustadas === 0) {
                notify.success("Contagem conferida", "Tudo batendo: nenhum ajuste foi necessário.");
            } else {
                notify.success(
                    "Inventário lançado",
                    `${r.ajustadas} ajuste(s) · ${r.semDiferenca} peça(s) sem diferença.`,
                );
            }
        },
        onError: (e) => notify.warning("Não deu para lançar o inventário", errorMessage(e)),
    });

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            size="tall"
            title="Contagem de inventário"
            description={peca ? `${peca.nome} · ${peca.sku}` : "Digite o que encontrou na prateleira. Em branco = não contei."}
            footer={
                <div className="flex flex-col gap-2">
                    {comDiferenca.length > 0 && (
                        <p className="text-sm text-warning-primary">
                            {comDiferenca.length === 1 ? "1 peça com diferença" : `${comDiferenca.length} peças com diferença`} ·{" "}
                            {conferidas.length - comDiferenca.length} batendo
                        </p>
                    )}
                    <div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
                        <Button size="lg" color="secondary" className="min-h-11" onClick={onClose}>
                            Cancelar
                        </Button>
                        <Button
                            size="lg"
                            color="primary"
                            className="min-h-11"
                            iconLeading={ClipboardCheck}
                            isDisabled={conferidas.length === 0}
                            isLoading={salvar.isPending}
                            showTextWhileLoading
                            onClick={() => salvar.mutate()}
                        >
                            Lançar {conferidas.length > 0 ? `${conferidas.length} contagem(ns)` : "contagem"}
                        </Button>
                    </div>
                </div>
            }
        >
            <div className="flex flex-col gap-4">
                {!peca && (
                    <div className="linha-de-filtros">
                        <Input
                            aria-label="Buscar peça para contar"
                            icon={SearchLg}
                            size="md"
                            type="search"
                            placeholder="Buscar peça"
                            value={busca}
                            onChange={setBusca}
                        />
                    </div>
                )}

                {!peca && lista.isPending ? (
                    <SkeletonList count={5} variant="line" />
                ) : itens.length === 0 ? (
                    <EmptyState
                        compact
                        icon={ClipboardCheck}
                        title="Nenhuma peça para contar"
                        description="Cadastre as peças no catálogo para poder conferir a prateleira."
                    />
                ) : (
                    <ul className="flex flex-col divide-y divide-secondary rounded-xl ring-1 ring-secondary ring-inset">
                        {itens.map((item) => {
                            const contado = contagens[item.pecaId];
                            const delta = contado === undefined ? null : Math.round((contado - item.saldo) * 1000) / 1000;
                            return (
                                <li key={item.pecaId} className="flex items-center justify-between gap-3 p-3">
                                    <div className="flex min-w-0 flex-col">
                                        <span className="font-medium text-primary">{item.nome}</span>
                                        <span className="text-xs text-quaternary">
                                            {item.sku}
                                            {item.localizacao ? ` · ${item.localizacao}` : ""} · sistema{" "}
                                            {quantidadeDePeca(item.saldo, item.unidade)}
                                        </span>
                                        {delta !== null && delta !== 0 && (
                                            <span className={cx("text-xs", delta > 0 ? "text-success-primary" : "text-error-primary")}>
                                                {delta > 0 ? "+" : "−"}
                                                {quantidadeDePeca(Math.abs(delta), item.unidade)}
                                            </span>
                                        )}
                                        {delta === 0 && <span className="text-xs text-tertiary">Batendo</span>}
                                    </div>
                                    <Input
                                        aria-label={`Quantidade contada de ${item.nome}`}
                                        inputMode="decimal"
                                        size="md"
                                        placeholder="—"
                                        value={contado === undefined ? "" : String(contado)}
                                        onChange={(v) => contar(item.pecaId, v)}
                                        className="w-24 shrink-0"
                                    />
                                </li>
                            );
                        })}
                    </ul>
                )}

                <div className="flex flex-col gap-1.5">
                    <label htmlFor="motivo-do-inventario" className="text-sm font-medium text-secondary">
                        Observação da contagem
                    </label>
                    <textarea
                        id="motivo-do-inventario"
                        value={motivo}
                        onChange={(e) => setMotivo(e.target.value)}
                        rows={2}
                        maxLength={MAX_MOTIVO_DE_MOVIMENTO}
                        placeholder="Ex.: conferência mensal da prateleira A"
                        className="w-full rounded-lg bg-primary px-3.5 py-2.5 text-md text-primary shadow-xs ring-1 ring-primary outline-focus-ring ring-inset placeholder:text-placeholder focus:ring-2 focus:ring-brand"
                    />
                    <p className="text-xs text-tertiary">Entra no motivo de cada ajuste. Em branco, vale "Contagem de inventário".</p>
                </div>
            </div>
        </BottomSheet>
    );
}
