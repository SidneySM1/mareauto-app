// Folha de transição de status (DOMINIO §3). Toda transição passa por aqui quando precisa de dado
// (motivo de cancelamento, justificativa de reabertura) e quando o servidor recusa com
// `409 transicao_invalida`: aí a folha mostra os `motivos[]` em vez de um toast que desaparece.
// A autoridade é sempre o servidor — a tela só evita pedir o que não vai passar.
import { useEffect, useState } from "react";
import { useMutation } from "@tanstack/react-query";
import { AlertTriangle } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { ChipGroup } from "@/components/shared/chip-group";
import { StatusBadge } from "@/components/shared/status-badge";
import { ApiError, errorMessage } from "@/lib/api";
import { type TransicaoInvalida, type TransicaoResponse, osApi } from "@/lib/api/os";
import type { ServiceOrderStatus } from "@/lib/api/types";
import { SERVICE_ORDER_STATUS_LABELS } from "@/lib/labels/base";
import { cancelReasons } from "@/lib/labels/os";
import { notify } from "@/lib/notify";

export interface TransicaoSheetProps {
    open: boolean;
    onClose: () => void;
    osId: string;
    osNumero: number;
    /** Status atual (define os motivos oferecidos). */
    de: ServiceOrderStatus;
    /** Status alvo. */
    para: ServiceOrderStatus | null;
    /** `rowVersion` do detalhe (API §0: divergência → 409 conflito_edicao). */
    rowVersion?: number;
    onConcluido?: (resposta: TransicaoResponse) => void;
}

/** Transições que exigem motivo (T06, T08, T12, T14, T18, T21, T24, T25b) ou justificativa (T28, T29). */
const EXIGE_MOTIVO: ServiceOrderStatus[] = ["Cancelled"];

export function TransicaoSheet({ open, onClose, osId, osNumero, de, para, rowVersion, onConcluido }: TransicaoSheetProps) {
    const [motivo, setMotivo] = useState<string | null>(null);
    const [justificativa, setJustificativa] = useState("");
    const [motivos, setMotivos] = useState<string[]>([]);
    const [erro, setErro] = useState<string | null>(null);

    useEffect(() => {
        if (!open) return;
        setMotivo(null);
        setJustificativa("");
        setMotivos([]);
        setErro(null);
    }, [open, para]);

    const exigeMotivo = !!para && EXIGE_MOTIVO.includes(para);
    // Reabrir (Delivered→InProgress) e desfazer cancelamento pedem justificativa escrita.
    const exigeJustificativa = !!para && ((de === "Delivered" && para === "InProgress") || de === "Cancelled");

    const aplicar = useMutation({
        mutationFn: () =>
            osApi.transicao(osId, {
                para: para!,
                ...(motivo ? { motivo } : {}),
                ...(justificativa.trim() ? { justificativa: justificativa.trim() } : {}),
                ...(rowVersion !== undefined ? { rowVersion } : {}),
            }),
        onSuccess: (resposta) => {
            notify.success(`OS #${osNumero} em ${SERVICE_ORDER_STATUS_LABELS[resposta.os.status].toLowerCase()}`, "Status atualizado.");
            onConcluido?.(resposta);
            onClose();
        },
        onError: (e) => {
            if (e instanceof ApiError && e.code === "transicao_invalida") {
                setMotivos((e.data as TransicaoInvalida | undefined)?.motivos ?? []);
                setErro(e.message);
                return;
            }
            if (e instanceof ApiError && e.code === "conflito_edicao") {
                setErro("Esta OS foi alterada por outra pessoa. Recarregue a tela e tente de novo.");
                return;
            }
            setErro(errorMessage(e, "Não deu para mudar o status agora."));
        },
    });

    const podeAplicar = !!para && (!exigeMotivo || !!motivo) && (!exigeJustificativa || justificativa.trim().length >= 3);

    return (
        <BottomSheet
            open={open && !!para}
            onClose={onClose}
            title={para ? `Mudar para ${SERVICE_ORDER_STATUS_LABELS[para]}` : "Mudar status"}
            description={`OS #${osNumero}`}
            footer={
                <div className="flex flex-col gap-2 sm:flex-row-reverse">
                    <Button
                        size="lg"
                        className="min-h-12 sm:w-48"
                        isDisabled={!podeAplicar}
                        isLoading={aplicar.isPending}
                        showTextWhileLoading
                        onClick={() => {
                            setErro(null);
                            aplicar.mutate();
                        }}
                    >
                        Confirmar
                    </Button>
                    <Button size="lg" color="secondary" className="min-h-12 sm:w-32" onClick={onClose}>
                        Voltar
                    </Button>
                </div>
            }
        >
            <div className="flex flex-col gap-4">
                <div className="flex items-center gap-2 text-sm text-tertiary">
                    <StatusBadge status={de} size="sm" />
                    <span aria-hidden="true">→</span>
                    {para && <StatusBadge status={para} size="sm" />}
                </div>

                {exigeMotivo && (
                    <div className="flex flex-col gap-2">
                        <span className="text-sm font-medium text-secondary">
                            Motivo <span className="text-brand-tertiary">*</span>
                        </span>
                        <ChipGroup
                            aria-label="Motivo do cancelamento"
                            options={cancelReasons(de).map((m) => ({ id: m.id, label: m.label }))}
                            value={motivo}
                            onChange={setMotivo}
                            allowEmpty={false}
                            size="md"
                        />
                    </div>
                )}

                <div className="flex flex-col gap-1.5">
                    <label htmlFor="justificativa" className="text-sm font-medium text-secondary">
                        {exigeJustificativa ? "Justificativa" : "Observação"}
                        {exigeJustificativa && <span className="text-brand-tertiary"> *</span>}
                    </label>
                    <textarea
                        id="justificativa"
                        rows={3}
                        maxLength={300}
                        value={justificativa}
                        onChange={(e) => setJustificativa(e.target.value)}
                        placeholder={exigeJustificativa ? "Por que esta OS está voltando?" : "Fica no histórico da OS."}
                        className="w-full rounded-lg bg-primary px-3.5 py-2.5 text-md text-primary shadow-xs ring-1 ring-primary outline-focus-ring ring-inset placeholder:text-placeholder focus:ring-2 focus:ring-brand"
                    />
                </div>

                {erro && (
                    <div role="alert" className="flex flex-col gap-1 rounded-lg bg-error-primary px-3 py-2 text-sm text-error-primary">
                        <p className="flex items-start gap-2 font-medium">
                            <AlertTriangle className="mt-0.5 size-4 shrink-0" />
                            {erro}
                        </p>
                        {motivos.length > 0 && (
                            <ul className="ml-6 list-disc">
                                {motivos.map((m) => (
                                    <li key={m}>{m}</li>
                                ))}
                            </ul>
                        )}
                    </div>
                )}
            </div>
        </BottomSheet>
    );
}
