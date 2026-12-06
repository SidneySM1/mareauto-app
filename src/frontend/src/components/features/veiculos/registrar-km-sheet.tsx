// "Registrar km" (VEI-06). Fluxo em dois tempos, igual ao do backend: a primeira tentativa com km
// menor volta um AVISO e não grava nada; a folha então pede o motivo e repete com `correcao=true`.
// Nunca bloqueia: quem está no balcão com o cliente esperando não pode travar por causa do odômetro.
import { useEffect, useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { ChipGroup } from "@/components/shared/chip-group";
import { KmInput } from "@/components/shared/km-input";
import { errorMessage } from "@/lib/api";
import { veiculosApi, veiculosKeys } from "@/lib/api/veiculos";
import { useAuth } from "@/lib/auth";
import { MOTIVOS_DE_CORRECAO_DE_KM } from "@/lib/labels/veiculos";
import { notify } from "@/lib/notify";
import { formatKm } from "@/utils/km";

export interface RegistrarKmSheetProps {
    open: boolean;
    onClose: () => void;
    veiculoId: string;
    kmAtual: number | null;
    placa?: string | null;
}

export function RegistrarKmSheet({ open, onClose, veiculoId, kmAtual, placa }: RegistrarKmSheetProps) {
    const { tenant } = useAuth();
    const tenantId = tenant?.id ?? null;
    const queryClient = useQueryClient();

    const [km, setKm] = useState<number | null>(null);
    const [aviso, setAviso] = useState<string | null>(null);
    const [motivo, setMotivo] = useState<string | null>(null);
    const [motivoLivre, setMotivoLivre] = useState("");
    const [erro, setErro] = useState<string | null>(null);

    // Abrir de novo começa limpo (a folha fica montada no DOM enquanto a ficha vive).
    useEffect(() => {
        if (open) {
            setKm(null);
            setAviso(null);
            setMotivo(null);
            setMotivoLivre("");
            setErro(null);
        }
    }, [open]);

    const registrar = useMutation({
        mutationFn: (correcao: boolean) =>
            veiculosApi.registrarKm(veiculoId, {
                km: km!,
                origem: "Manual",
                correcao: correcao || undefined,
                motivoCorrecao: correcao ? motivoFinal() : undefined,
            }),
        onSuccess: (r) => {
            if (r.aviso) {
                // Nada foi gravado: a folha passa a pedir o motivo da correção.
                setAviso(r.aviso);
                return;
            }
            queryClient.invalidateQueries({ queryKey: veiculosKeys.ficha(tenantId, veiculoId) });
            queryClient.invalidateQueries({ queryKey: ["veiculos", tenantId, "lista"] });
            notify.success(`Km atualizado para ${formatKm(r.kmAtual)}`, placa ? `Veículo ${placa}` : undefined);
            onClose();
        },
        onError: (e) => setErro(errorMessage(e, "Não deu para registrar o km agora.")),
    });

    function motivoFinal() {
        return motivo === "Outro" ? motivoLivre.trim() : (motivo ?? "");
    }

    const precisaMotivo = !!aviso;
    const podeConfirmar = km !== null && km >= 0 && (!precisaMotivo || motivoFinal().length > 0);

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            title="Registrar quilometragem"
            description={kmAtual !== null ? `Último registro: ${formatKm(kmAtual)}` : undefined}
            footer={
                <div className="flex flex-col gap-2 sm:flex-row-reverse">
                    <Button
                        size="lg"
                        className="min-h-12 flex-1"
                        isDisabled={!podeConfirmar}
                        isLoading={registrar.isPending}
                        showTextWhileLoading
                        onClick={() => registrar.mutate(precisaMotivo)}
                    >
                        {precisaMotivo ? "Confirmar correção" : "Registrar"}
                    </Button>
                    <Button size="lg" color="secondary" className="min-h-12 flex-1" onClick={onClose}>
                        Cancelar
                    </Button>
                </div>
            }
        >
            <div className="flex flex-col gap-4">
                <KmInput
                    value={km}
                    onChange={(v) => {
                        setKm(v);
                        // Mudar o número reinicia o aviso: pode ser que agora seja maior.
                        setAviso(null);
                        setErro(null);
                    }}
                    lastKm={kmAtual}
                    autoFocus
                    size="lg"
                    error={erro}
                />

                {precisaMotivo && (
                    <div className="flex flex-col gap-2 rounded-lg bg-warning-primary p-3">
                        <p className="text-sm font-medium text-warning-primary">{aviso}</p>
                        <p className="text-xs text-warning-primary">
                            Dá para registrar assim mesmo. Diga o motivo — a correção fica no histórico e não entra na
                            média de km por dia.
                        </p>
                        <ChipGroup
                            aria-label="Motivo da correção"
                            options={MOTIVOS_DE_CORRECAO_DE_KM.map((m) => ({ id: m, label: m }))}
                            value={motivo}
                            onChange={setMotivo}
                            size="sm"
                        />
                        {motivo === "Outro" && (
                            <Input
                                label="Qual o motivo?"
                                placeholder="Ex.: painel substituído na concessionária"
                                value={motivoLivre}
                                onChange={(v: string) => setMotivoLivre(v)}
                                size="md"
                                maxLength={60}
                            />
                        )}
                    </div>
                )}
            </div>
        </BottomSheet>
    );
}
