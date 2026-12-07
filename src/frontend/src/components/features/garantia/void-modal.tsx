// "Anular garantia" (API §12 `PUT /api/garantias/{id}` com `{status:"Void", motivo}`).
//
// Anular é decisão de Dono/Gerente e tira um direito do cliente, então o modal pede o MOTIVO por
// escrito antes de liberar o botão: é o texto que fica no histórico (ActivityLog com destaque) e o
// que a oficina mostra se o cliente perguntar. Não há "desfazer" — o aviso diz isso.
import { useEffect, useState } from "react";
import { Heading as AriaHeading } from "react-aria-components";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { AlertTriangle } from "@untitledui/icons";
import { Dialog, Modal, ModalOverlay } from "@/components/application/modals/modal";
import { Button } from "@/components/base/buttons/button";
import { FeaturedIcon } from "@/components/foundations/featured-icon/featured-icon";
import { errorMessage } from "@/lib/api";
import type { GarantiaItem } from "@/lib/api/garantia";
import { garantiaApi, garantiaKeys } from "@/lib/api/garantia";
import { useAuth } from "@/lib/auth";
import { MAX_MOTIVO_ANULACAO, validadeDeGarantia } from "@/lib/labels/garantia";
import { notify } from "@/lib/notify";

/** Motivos que aparecem de verdade no balcão — clicar preenche o texto, que segue editável. */
const MOTIVOS_COMUNS = [
    "Peça fornecida pelo cliente",
    "Uso indevido do veículo",
    "Manutenção feita em outra oficina",
    "Serviço recusado pelo cliente depois",
];

export interface VoidModalProps {
    /** Garantia em anulação; null fecha o modal. */
    garantia: GarantiaItem | null;
    isOpen: boolean;
    onClose: () => void;
}

export function VoidModal({ garantia, isOpen, onClose }: VoidModalProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();
    const [motivo, setMotivo] = useState("");

    useEffect(() => {
        if (isOpen) setMotivo(garantia?.motivoAnulacao ?? "");
    }, [isOpen, garantia]);

    const anular = useMutation({
        mutationFn: () => garantiaApi.anular(garantia!.id, motivo.trim(), garantia!.rowVersion),
        onSuccess: (atualizada) => {
            queryClient.invalidateQueries({ queryKey: garantiaKeys.todas(tenant?.id) });
            notify.success("Garantia anulada", `${atualizada.descricao} não vale mais.`);
            onClose();
        },
        onError: (e) => notify.warning("Não deu para anular", errorMessage(e)),
    });

    const podeAnular = motivo.trim().length >= 3 && !anular.isPending;

    return (
        <ModalOverlay isOpen={isOpen} isDismissable={!anular.isPending} onOpenChange={(aberto) => !aberto && onClose()}>
            <Modal>
                <Dialog>
                    <div className="w-full max-w-[440px] overflow-hidden rounded-2xl bg-primary shadow-xl">
                        <div className="flex flex-col gap-4 px-4 pt-5 sm:px-6 sm:pt-6">
                            <FeaturedIcon icon={AlertTriangle} theme="light" color="error" size="md" />
                            <div className="flex flex-col gap-1">
                                <AriaHeading slot="title" className="text-md font-semibold text-primary">
                                    Anular garantia
                                </AriaHeading>
                                {garantia && (
                                    <p className="text-sm text-tertiary">
                                        <strong className="text-primary">{garantia.descricao}</strong>
                                        {garantia.osNumero > 0 ? ` · OS #${garantia.osNumero}` : ""}
                                        {garantia.veiculo ? ` · ${garantia.veiculo.placaFormatada}` : ""}
                                        <br />
                                        {validadeDeGarantia(garantia.ate, garantia.ateKm)}
                                    </p>
                                )}
                            </div>

                            <p className="rounded-lg bg-warning-secondary p-3 text-sm text-warning-primary">
                                Depois de anulada, a garantia não aparece mais como vigente e não pode ser acionada. Não há como desfazer.
                            </p>

                            <div className="flex flex-col gap-2">
                                <label htmlFor="motivo-anulacao" className="text-sm font-medium text-secondary">
                                    Motivo da anulação
                                </label>
                                <div className="flex flex-wrap gap-2">
                                    {MOTIVOS_COMUNS.map((texto) => (
                                        <button
                                            key={texto}
                                            type="button"
                                            onClick={() => setMotivo(texto)}
                                            disabled={anular.isPending}
                                            className="min-h-11 rounded-full px-3 text-sm text-secondary ring-1 ring-secondary outline-focus-ring ring-inset hover:bg-secondary focus-visible:outline-2"
                                        >
                                            {texto}
                                        </button>
                                    ))}
                                </div>
                                <textarea
                                    id="motivo-anulacao"
                                    value={motivo}
                                    onChange={(evento) => setMotivo(evento.target.value.slice(0, MAX_MOTIVO_ANULACAO))}
                                    rows={3}
                                    maxLength={MAX_MOTIVO_ANULACAO}
                                    placeholder="Ex.: pastilha trazida pelo cliente, sem nota fiscal."
                                    disabled={anular.isPending}
                                    className="block w-full resize-none rounded-lg bg-primary px-3 py-2.5 text-md text-primary shadow-xs ring-1 ring-primary outline-hidden ring-inset placeholder:text-placeholder focus:ring-2 focus:ring-brand disabled:bg-disabled_subtle"
                                />
                                <span className="self-end text-xs text-quaternary tabular-nums">
                                    {motivo.length}/{MAX_MOTIVO_ANULACAO}
                                </span>
                            </div>

                            {anular.isError && (
                                <p role="alert" className="text-sm text-error-primary">
                                    {errorMessage(anular.error, "Não deu para anular. Tente de novo.")}
                                </p>
                            )}
                        </div>

                        <div className="mt-6 grid grid-cols-2 gap-3 border-t border-secondary p-4 sm:px-6">
                            <Button color="secondary" size="lg" className="min-h-11" isDisabled={anular.isPending} onClick={onClose}>
                                Cancelar
                            </Button>
                            <Button
                                color="primary-destructive"
                                size="lg"
                                className="min-h-11"
                                isDisabled={!podeAnular}
                                isLoading={anular.isPending}
                                showTextWhileLoading
                                onClick={() => anular.mutate()}
                            >
                                Anular
                            </Button>
                        </div>
                    </div>
                </Dialog>
            </Modal>
        </ModalOverlay>
    );
}
