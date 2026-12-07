// "Mudar previsão" (EXE-07) a partir do pátio. O motivo é OBRIGATÓRIO porque o cliente é avisado:
// `service_order.eta_changed` sai com o texto que o mecânico escreveu (coalescido 30 min,
// NOTIFICACOES §3). Prometer de novo sem dizer por quê é o que gera a ligação de cobrança.
//
// A rota é a do módulo `os` (`POST /api/os/{id}/prazo`, já exposta em `osApi.alterarPrazo`): o pátio
// reaproveita em vez de criar uma segunda rota para a mesma mudança.
import { useEffect, useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { ChipGroup } from "@/components/shared/chip-group";
import { errorMessage } from "@/lib/api";
import { execucaoKeys } from "@/lib/api/execucao";
import { osApi } from "@/lib/api/os";
import { useAuth } from "@/lib/auth";
import { notify } from "@/lib/notify";

export interface EtaSheetProps {
    open: boolean;
    onClose: () => void;
    osId: string;
    osNumero?: number | null;
    /** Prazo atual (ISO UTC), para pré-preencher o campo. */
    prazoAtual?: string | null;
    onSaved?: () => void;
}

/** Motivos que o pátio usa de verdade; "Outro" abre o campo de texto. */
const MOTIVOS = [
    { id: "peca", label: "Peça atrasou" },
    { id: "servico", label: "Serviço maior que o previsto" },
    { id: "fila", label: "Fila da oficina" },
    { id: "terceiro", label: "Esperando terceiro" },
    { id: "outro", label: "Outro" },
];

/** ISO UTC → valor de `datetime-local` (sem fuso, no horário local do aparelho). */
function paraCampo(iso: string | null | undefined): string {
    const data = iso ? new Date(iso) : new Date(Date.now() + 2 * 60 * 60_000);
    if (Number.isNaN(data.getTime())) return "";
    const pad = (n: number) => String(n).padStart(2, "0");
    return `${data.getFullYear()}-${pad(data.getMonth() + 1)}-${pad(data.getDate())}T${pad(data.getHours())}:${pad(data.getMinutes())}`;
}

export function EtaSheet({ open, onClose, osId, osNumero, prazoAtual, onSaved }: EtaSheetProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();

    const [quando, setQuando] = useState(() => paraCampo(prazoAtual));
    const [motivo, setMotivo] = useState<string | null>("peca");
    const [texto, setTexto] = useState("");
    const [erro, setErro] = useState<string | null>(null);

    useEffect(() => {
        if (!open) return;
        setQuando(paraCampo(prazoAtual));
        setMotivo("peca");
        setTexto("");
        setErro(null);
    }, [open, prazoAtual]);

    const motivoFinal = motivo === "outro" ? texto.trim() : (MOTIVOS.find((m) => m.id === motivo)?.label ?? "");

    const salvar = useMutation({
        mutationFn: () =>
            osApi.alterarPrazo(osId, { prazo: new Date(quando).toISOString(), motivo: motivoFinal }),
        onSuccess: async () => {
            notify.success(`Previsão alterada${osNumero ? ` · OS #${osNumero}` : ""}`, "O cliente foi avisado.");
            await queryClient.invalidateQueries({ queryKey: execucaoKeys.todas(tenant?.id) });
            await queryClient.invalidateQueries({ queryKey: ["os", tenant?.id ?? null] });
            onSaved?.();
            onClose();
        },
        onError: (error) => setErro(errorMessage(error, "Não deu para alterar a previsão. Tente de novo.")),
    });

    const podeEnviar = !!quando && !!motivoFinal && !salvar.isPending;

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            title="Mudar previsão"
            description="O cliente recebe o novo prazo e o motivo."
            isDismissable={!salvar.isPending}
            footer={
                <div className="flex flex-col gap-3 sm:flex-row-reverse">
                    <Button
                        size="lg"
                        className="min-h-14 flex-1"
                        isDisabled={!podeEnviar}
                        isLoading={salvar.isPending}
                        onClick={() => salvar.mutate()}
                    >
                        Avisar o cliente
                    </Button>
                    <Button size="lg" color="secondary" className="min-h-14" isDisabled={salvar.isPending} onClick={onClose}>
                        Cancelar
                    </Button>
                </div>
            }
        >
            <div className="flex flex-col gap-4 pb-2">
                <label className="flex flex-col gap-1.5">
                    <span className="text-sm font-medium text-secondary">Nova previsão</span>
                    <input
                        type="datetime-local"
                        value={quando}
                        disabled={salvar.isPending}
                        onChange={(e) => setQuando(e.target.value)}
                        className="min-h-14 rounded-lg bg-primary px-3 text-md text-primary ring-1 ring-primary outline-focus-ring ring-inset focus-visible:outline-2"
                    />
                </label>

                <div className="flex flex-col gap-2">
                    <span className="text-sm font-medium text-secondary">Motivo</span>
                    <ChipGroup aria-label="Motivo da mudança" allowEmpty={false} options={MOTIVOS} value={motivo} onChange={setMotivo} />
                </div>

                {motivo === "outro" && (
                    <Input
                        label="Diga o motivo"
                        placeholder="Ex.: o cliente pediu mais um serviço"
                        value={texto}
                        isDisabled={salvar.isPending}
                        onChange={(valor) => setTexto(String(valor).slice(0, 200))}
                    />
                )}

                {erro && <p className="text-sm text-error-primary">{erro}</p>}
            </div>
        </BottomSheet>
    );
}
