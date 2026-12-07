// Folha de pedido de peça (EXE-04). O pedido existe COM OU SEM o módulo Estoque: é a conversa
// "preciso desta peça" entre o pátio e o balcão.
//
// Dois caminhos de propósito: peça do CATÁLOGO (quando o mecânico sabe o que é) e TEXTO LIVRE (o caso
// normal com o carro no elevador — exigir cadastro antes do pedido pararia o serviço).
//
// A urgência é a decisão que importa e por isso está em dois botões grandes com a consequência
// escrita: "Para o serviço" leva a OS para Aguardando peças (T20/T22) e pausa o cronômetro de quem
// pediu (RN-23). Ninguém deveria descobrir isso depois.
import { useEffect, useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Package, XClose } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { CatalogSearch } from "@/components/shared/catalog-search";
import { QuantityStepper } from "@/components/shared/quantity-stepper";
import { ApiError, errorMessage } from "@/lib/api";
import { type PedidoDePecaResposta, execucaoApi, execucaoKeys } from "@/lib/api/execucao";
import type { PartRequestUrgency } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { PART_REQUEST_URGENCY_HINTS, PART_REQUEST_URGENCY_LABELS } from "@/lib/labels/execucao";
import { notify } from "@/lib/notify";
import { cx } from "@/utils/cx";

export interface PartRequestSheetProps {
    open: boolean;
    onClose: () => void;
    osId: string;
    osNumero?: number | null;
    /** Item do orçamento que depende da peça (quando o pedido nasce de um item). */
    quoteItemId?: string | null;
    /** Descrição sugerida (ex.: a descrição do item). */
    descricaoInicial?: string | null;
    onCreated?: (resposta: PedidoDePecaResposta) => void;
}

export function PartRequestSheet({
    open,
    onClose,
    osId,
    osNumero,
    quoteItemId,
    descricaoInicial,
    onCreated,
}: PartRequestSheetProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();

    const [pecaId, setPecaId] = useState<string | null>(null);
    const [descricao, setDescricao] = useState(descricaoInicial ?? "");
    const [quantidade, setQuantidade] = useState(1);
    const [urgencia, setUrgencia] = useState<PartRequestUrgency>("Normal");
    const [nota, setNota] = useState("");
    const [erro, setErro] = useState<string | null>(null);
    const [erroCampos, setErroCampos] = useState<Record<string, string>>({});

    useEffect(() => {
        if (!open) return;
        setPecaId(null);
        setDescricao(descricaoInicial ?? "");
        setQuantidade(1);
        setUrgencia("Normal");
        setNota("");
        setErro(null);
        setErroCampos({});
    }, [open, descricaoInicial]);

    const pedir = useMutation({
        mutationFn: () =>
            execucaoApi.pedirPeca(osId, {
                pecaId,
                descricao: descricao.trim() || null,
                quantidade,
                urgencia,
                quoteItemId: quoteItemId ?? null,
                nota: nota.trim() || null,
            }),
        onSuccess: async (resposta) => {
            notify.success(
                urgencia === "Blocking" ? "Peça pedida · OS parada" : "Peça pedida",
                urgencia === "Blocking"
                    ? "O estoque foi avisado e a OS foi para Aguardando peças."
                    : "O estoque foi avisado. Você pode seguir trabalhando.",
            );
            await queryClient.invalidateQueries({ queryKey: execucaoKeys.todas(tenant?.id) });
            await queryClient.invalidateQueries({ queryKey: ["os", tenant?.id ?? null] });
            onCreated?.(resposta);
            onClose();
        },
        onError: (error) => {
            if (error instanceof ApiError && error.fields) setErroCampos(error.fields);
            setErro(errorMessage(error, "Não deu para registrar o pedido agora. Tente de novo."));
        },
    });

    const podeEnviar = !!descricao.trim() && quantidade > 0 && !pedir.isPending;

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            title="Pedir peça"
            description={osNumero ? `OS #${osNumero}` : undefined}
            size="tall"
            isDismissable={!pedir.isPending}
            footer={
                <div className="flex flex-col gap-3 sm:flex-row-reverse">
                    <Button
                        size="lg"
                        className="min-h-14 flex-1"
                        color={urgencia === "Blocking" ? "primary-warning" : "primary"}
                        isDisabled={!podeEnviar}
                        isLoading={pedir.isPending}
                        onClick={() => pedir.mutate()}
                    >
                        {urgencia === "Blocking" ? "Pedir e parar a OS" : "Pedir peça"}
                    </Button>
                    <Button size="lg" color="secondary" className="min-h-14" isDisabled={pedir.isPending} onClick={onClose}>
                        Cancelar
                    </Button>
                </div>
            }
        >
            <div className="flex flex-col gap-5 pb-2">
                {pecaId ? (
                    <div className="flex items-center gap-3 rounded-xl bg-secondary p-3">
                        <Package className="size-5 shrink-0 text-fg-quaternary" />
                        <p className="min-w-0 flex-1 truncate text-md font-medium text-primary">{descricao}</p>
                        <Button
                            size="sm"
                            color="tertiary"
                            iconLeading={XClose}
                            aria-label="Trocar peça"
                            onClick={() => {
                                setPecaId(null);
                                setDescricao("");
                            }}
                        />
                    </div>
                ) : (
                    <>
                        <CatalogSearch
                            types={["peca"]}
                            label="Buscar no catálogo"
                            placeholder="Ex.: pastilha, filtro de óleo, FO-1234"
                            onPick={(item) => {
                                setPecaId(item.id);
                                setDescricao(item.nome);
                            }}
                        />
                        <Input
                            label="Ou escreva o que precisa"
                            placeholder="Ex.: coxim do amortecedor dianteiro esquerdo"
                            value={descricao}
                            isInvalid={!!erroCampos.descricao}
                            hint={erroCampos.descricao}
                            isDisabled={pedir.isPending}
                            onChange={(valor) => setDescricao(String(valor).slice(0, 200))}
                        />
                    </>
                )}

                <div>
                    <p className="mb-1.5 text-sm font-medium text-secondary">Quantidade</p>
                    <QuantityStepper value={quantidade} onChange={(v) => setQuantidade(v || 1)} min={1} aria-label="Quantidade" />
                </div>

                <fieldset className="flex flex-col gap-2">
                    <legend className="mb-1.5 text-sm font-medium text-secondary">Urgência</legend>
                    {(["Normal", "Blocking"] as PartRequestUrgency[]).map((opcao) => (
                        <button
                            key={opcao}
                            type="button"
                            aria-pressed={urgencia === opcao}
                            disabled={pedir.isPending}
                            onClick={() => setUrgencia(opcao)}
                            className={cx(
                                "flex min-h-14 flex-col items-start justify-center rounded-xl px-4 py-2.5 text-left ring-1 outline-focus-ring transition ring-inset focus-visible:outline-2",
                                urgencia === opcao
                                    ? opcao === "Blocking"
                                      ? "bg-warning-primary ring-warning"
                                      : "bg-brand-primary ring-brand"
                                    : "bg-primary ring-primary hover:bg-primary_hover",
                            )}
                        >
                            <span className="text-md font-semibold text-primary">{PART_REQUEST_URGENCY_LABELS[opcao]}</span>
                            <span className="text-xs text-tertiary">{PART_REQUEST_URGENCY_HINTS[opcao]}</span>
                        </button>
                    ))}
                </fieldset>

                <Input
                    label="Recado para o estoque (opcional)"
                    placeholder="Ex.: qualquer marca serve"
                    value={nota}
                    isDisabled={pedir.isPending}
                    onChange={(valor) => setNota(String(valor).slice(0, 200))}
                />

                {erro && <p className="text-sm text-error-primary">{erro}</p>}
            </div>
        </BottomSheet>
    );
}
