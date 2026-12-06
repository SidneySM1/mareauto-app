// Reajuste em lote (TELAS §3.18; CAT-05): escolhe alvo e percentual, VÊ a prévia item a item e só
// depois aplica. Só Dono e Gerente chegam aqui (`catalogo.reajustar`) e a aplicação é auditada.
import { useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Button } from "@/components/base/buttons/button";
import { Select } from "@/components/base/select/select";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { PercentInput } from "@/components/shared/percent-input";
import { errorMessage } from "@/lib/api";
import { type ReajusteAlvo, type ReajusteResultado, catalogoApi, catalogoKeys } from "@/lib/api/catalogo";
import { useAuth } from "@/lib/auth";
import { REAJUSTE_ALVO_LABELS } from "@/lib/labels/catalogo";
import { notify } from "@/lib/notify";
import { formatMoney } from "@/utils/money";

export interface ReajusteModalProps {
    open: boolean;
    onClose: () => void;
    /** Aba de onde foi aberto (serviços ou peças). */
    alvoInicial: ReajusteAlvo;
    categorias: string[];
}

export function ReajusteModal({ open, onClose, alvoInicial, categorias }: ReajusteModalProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();
    const [alvo, setAlvo] = useState<ReajusteAlvo>(alvoInicial);
    const [percentual, setPercentual] = useState<number | null>(null);
    const [categoria, setCategoria] = useState<string>("todas");
    const [previa, setPrevia] = useState<ReajusteResultado | null>(null);

    const calcular = useMutation({
        mutationFn: () =>
            catalogoApi.reajuste({
                alvo,
                percentual: percentual ?? 0,
                categoria: categoria === "todas" ? null : categoria,
                previa: true,
            }),
        onSuccess: setPrevia,
        onError: (erro) => notify.warning("Não deu para calcular a prévia", errorMessage(erro)),
    });

    const aplicar = useMutation({
        mutationFn: () =>
            catalogoApi.reajuste({
                alvo,
                percentual: percentual ?? 0,
                categoria: categoria === "todas" ? null : categoria,
                previa: false,
            }),
        onSuccess: (resultado) => {
            queryClient.invalidateQueries({ queryKey: catalogoKeys.todos(tenant?.id) });
            notify.success(
                `${resultado.total} ${resultado.total === 1 ? "preço reajustado" : "preços reajustados"}`,
                `${REAJUSTE_ALVO_LABELS[resultado.alvo]} · ${resultado.percentual}%`,
            );
            fechar();
        },
        onError: (erro) => notify.warning("Não deu para aplicar o reajuste", errorMessage(erro)),
    });

    const fechar = () => {
        setPrevia(null);
        setPercentual(null);
        setCategoria("todas");
        onClose();
    };

    const ocupado = calcular.isPending || aplicar.isPending;
    const percentualOk = percentual !== null && percentual !== 0;

    return (
        <BottomSheet
            open={open}
            onClose={fechar}
            isDismissable={!ocupado}
            title="Reajuste em lote"
            description="Confira a prévia antes de aplicar. A mudança fica registrada na auditoria."
            size="tall"
            desktopWidthClassName="sm:max-w-[640px]"
            footer={
                <div className="flex flex-col gap-2 sm:flex-row sm:justify-end">
                    <Button color="secondary" size="lg" onClick={fechar} isDisabled={ocupado} className="min-h-11 sm:min-w-32">
                        Cancelar
                    </Button>
                    {previa ? (
                        <Button
                            size="lg"
                            onClick={() => aplicar.mutate()}
                            isLoading={aplicar.isPending}
                            showTextWhileLoading
                            isDisabled={previa.total === 0}
                            className="min-h-11 sm:min-w-40"
                        >
                            Aplicar em {previa.total}
                        </Button>
                    ) : (
                        <Button
                            size="lg"
                            onClick={() => calcular.mutate()}
                            isLoading={calcular.isPending}
                            showTextWhileLoading
                            isDisabled={!percentualOk}
                            className="min-h-11 sm:min-w-40"
                        >
                            Ver prévia
                        </Button>
                    )}
                </div>
            }
        >
            <div className="flex flex-col gap-4 pb-2">
                <div className="grid gap-4 sm:grid-cols-2">
                    <Select
                        label="Reajustar"
                        value={alvo}
                        onChange={(v) => {
                            setAlvo(v as ReajusteAlvo);
                            setPrevia(null);
                            setCategoria("todas");
                        }}
                        options={[
                            { id: "servicos", label: REAJUSTE_ALVO_LABELS.servicos },
                            { id: "pecas", label: REAJUSTE_ALVO_LABELS.pecas },
                        ]}
                    />
                    <PercentInput
                        label="Percentual"
                        value={percentual}
                        onChange={(v) => {
                            setPercentual(v);
                            setPrevia(null);
                        }}
                        allowNegative
                        hint="Negativo abaixa o preço."
                    />
                </div>

                <Select
                    label={alvo === "servicos" ? "Categoria" : "Fabricante"}
                    value={categoria}
                    onChange={(v) => {
                        setCategoria(v);
                        setPrevia(null);
                    }}
                    options={[{ id: "todas", label: "Todos" }, ...categorias.map((c) => ({ id: c, label: c }))]}
                />

                {previa && (
                    <div className="flex flex-col gap-2">
                        <div className="flex flex-wrap items-center justify-between gap-2 rounded-lg bg-secondary p-3 text-sm">
                            <span className="text-secondary">
                                {previa.total} {previa.total === 1 ? "item" : "itens"} · {previa.percentual}%
                            </span>
                            <span className="text-tertiary">
                                {formatMoney(previa.somaAntes)} → <span className="font-semibold text-primary">{formatMoney(previa.somaDepois)}</span>
                            </span>
                        </div>

                        {previa.total === 0 ? (
                            <p className="rounded-lg bg-secondary p-4 text-sm text-tertiary">
                                Nenhum preço muda com este percentual e filtro.
                            </p>
                        ) : (
                            <ul className="max-h-72 divide-y divide-secondary overflow-y-auto rounded-lg ring-1 ring-secondary ring-inset">
                                {previa.itens.map((item) => (
                                    <li key={`${item.tipo}-${item.id}`} className="flex items-center gap-3 p-3">
                                        <span className="min-w-0 flex-1">
                                            <span className="block truncate text-sm font-medium text-primary">{item.nome}</span>
                                            <span className="font-mono text-xs text-tertiary">{item.codigo}</span>
                                        </span>
                                        <span className="shrink-0 text-sm text-tertiary tabular-nums">{formatMoney(item.precoAntes)}</span>
                                        <span aria-hidden="true" className="shrink-0 text-tertiary">
                                            →
                                        </span>
                                        <span className="shrink-0 text-sm font-semibold text-primary tabular-nums">{formatMoney(item.precoDepois)}</span>
                                    </li>
                                ))}
                            </ul>
                        )}
                    </div>
                )}
            </div>
        </BottomSheet>
    );
}
