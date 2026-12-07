// Folha de pausa do cronômetro (EXE-02): motivo em CHIPS, porque o mecânico está de pé, no celular,
// com a mão suja — escolher numa lista de cinco alvos de 44 px é um toque; digitar não é.
//
// "Esperando peça" é o motivo que tem consequência: o servidor devolve `sugestao:"aguardando_pecas"`
// e a tela oferece registrar o pedido de peça, que é o que de fato para a OS (T20/T22 exigem pedido
// registrado — RN-23). Pausar sozinho só para o relógio.
import { useEffect, useState } from "react";
import { useMutation } from "@tanstack/react-query";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { ChipGroup } from "@/components/shared/chip-group";
import { errorMessage } from "@/lib/api";
import { type CronometroResposta, execucaoApi } from "@/lib/api/execucao";
import type { PauseReason } from "@/lib/api/types";
import { PAUSE_REASON_HINTS, PAUSE_REASON_LABELS, PAUSE_REASON_ORDER } from "@/lib/labels/execucao";
import { notify } from "@/lib/notify";

export interface PauseReasonSheetProps {
    open: boolean;
    onClose: () => void;
    osId: string;
    osNumero?: number | null;
    /** Chamado depois de pausar; `sugestao` vem preenchida quando o motivo foi peça. */
    onPaused?: (resposta: CronometroResposta) => void;
    /** Abre a folha de pedido de peça (a tela decide; aqui só sugerimos). */
    onPedirPeca?: () => void;
}

export function PauseReasonSheet({ open, onClose, osId, osNumero, onPaused, onPedirPeca }: PauseReasonSheetProps) {
    const [motivo, setMotivo] = useState<PauseReason>("Break");
    const [nota, setNota] = useState("");
    const [erro, setErro] = useState<string | null>(null);

    useEffect(() => {
        if (!open) return;
        setMotivo("Break");
        setNota("");
        setErro(null);
    }, [open]);

    const pausar = useMutation({
        mutationFn: () => execucaoApi.pausar(osId, { motivo, nota: nota.trim() || null }),
        onSuccess: (resposta) => {
            notify.success(
                `Cronômetro pausado${osNumero ? ` · OS #${osNumero}` : ""}`,
                PAUSE_REASON_LABELS[motivo],
            );
            onPaused?.(resposta);
            if (resposta.sugestao === "aguardando_pecas" && onPedirPeca) onPedirPeca();
            onClose();
        },
        onError: (error) => setErro(errorMessage(error, "Não deu para pausar agora. Tente de novo.")),
    });

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            title="Pausar o serviço"
            description="Por que você está parando agora?"
            isDismissable={!pausar.isPending}
            footer={
                <div className="flex flex-col gap-3 sm:flex-row-reverse">
                    <Button
                        size="lg"
                        className="min-h-14 flex-1"
                        isLoading={pausar.isPending}
                        onClick={() => pausar.mutate()}
                    >
                        Pausar
                    </Button>
                    <Button size="lg" color="secondary" className="min-h-14" isDisabled={pausar.isPending} onClick={onClose}>
                        Voltar
                    </Button>
                </div>
            }
        >
            <div className="flex flex-col gap-4 pb-2">
                <ChipGroup
                    aria-label="Motivo da pausa"
                    allowEmpty={false}
                    options={PAUSE_REASON_ORDER.map((m) => ({ id: m, label: PAUSE_REASON_LABELS[m] }))}
                    value={motivo}
                    onChange={(valor) => valor && setMotivo(valor as PauseReason)}
                />

                <p className="text-sm text-tertiary">{PAUSE_REASON_HINTS[motivo]}</p>

                <Input
                    label="Observação (opcional)"
                    placeholder="Ex.: falta a peça do kit de freio"
                    value={nota}
                    isDisabled={pausar.isPending}
                    onChange={(valor) => setNota(String(valor).slice(0, 500))}
                />

                {erro && <p className="text-sm text-error-primary">{erro}</p>}
            </div>
        </BottomSheet>
    );
}
