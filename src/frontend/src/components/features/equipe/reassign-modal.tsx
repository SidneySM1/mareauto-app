// "Reatribuir OS do dia" (TELAS §3.25; EQP-04, P1): modal "de → para" entre mecânicos.
// A rota é `POST /api/equipe/{id}/reatribuir-os` (API §2), mas quem a IMPLEMENTA é o módulo `execucao`
// (a ação mexe em `ServiceOrder` e usa `execucao.reatribuir_lote`). Enquanto o Pátio não entrar, a
// chamada volta 404/403 e o modal explica isso em vez de mostrar um erro técnico.
import { useEffect, useState } from "react";
import { Heading as AriaHeading } from "react-aria-components";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Dialog, Modal, ModalOverlay } from "@/components/application/modals/modal";
import { Button } from "@/components/base/buttons/button";
import { Select } from "@/components/base/select/select";
import { FeaturedIcon } from "@/components/foundations/featured-icon/featured-icon";
import { Shuffle01 } from "@untitledui/icons";
import { ApiError, errorMessage } from "@/lib/api";
import type { Membro } from "@/lib/api/equipe";
import { equipeApi } from "@/lib/api/equipe";
import { useAuth } from "@/lib/auth";
import { notify } from "@/lib/notify";

interface ReassignModalProps {
    isOpen: boolean;
    onClose: () => void;
    /** Equipe já carregada pela tela (evita uma segunda consulta). */
    membros: Membro[];
    /** Pré-seleciona o "de" quando o modal abre a partir de um membro. */
    deInicial?: string | null;
}

/** Quem conduz trabalho no pátio (CONTEXTO §4.3: Mechanic e MechanicAssistant). */
const PAPEIS_DE_PATIO = ["Mechanic", "MechanicAssistant"] as const;

function hoje() {
    return new Date().toISOString().slice(0, 10);
}

export function ReassignModal({ isOpen, onClose, membros, deInicial }: ReassignModalProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();
    const [de, setDe] = useState<string | null>(deInicial ?? null);
    const [para, setPara] = useState<string | null>(null);
    const [erro, setErro] = useState<string | null>(null);

    useEffect(() => {
        if (isOpen) {
            setDe(deInicial ?? null);
            setPara(null);
            setErro(null);
        }
    }, [isOpen, deInicial]);

    const elegiveis = membros.filter((m) => m.ativo && PAPEIS_DE_PATIO.includes(m.papel as (typeof PAPEIS_DE_PATIO)[number]));
    const opcoes = elegiveis.map((m) => ({ id: m.id, label: m.nome, supportingText: m.papelRotulo }));

    const reatribuir = useMutation({
        mutationFn: () => equipeApi.reatribuirOs(de!, { paraUsuarioId: para!, data: hoje() }),
        onSuccess: (resultado) => {
            queryClient.invalidateQueries({ queryKey: ["equipe", tenant?.id ?? null] });
            queryClient.invalidateQueries({ queryKey: ["os", tenant?.id ?? null] });
            notify.success(
                `${resultado.reatribuidas} OS reatribuída${resultado.reatribuidas === 1 ? "" : "s"}`,
                "O novo responsável foi avisado.",
            );
            onClose();
        },
        onError: (error) => {
            const indisponivel = error instanceof ApiError && (error.status === 404 || error.code === "modulo_desligado");
            setErro(
                indisponivel
                    ? "A reatribuição em lote entra junto com o módulo Pátio (execução). Por enquanto troque o mecânico dentro de cada OS."
                    : errorMessage(error, "Não deu para reatribuir agora. Tente de novo."),
            );
        },
    });

    const mesmaPessoa = !!de && de === para;
    const podeEnviar = !!de && !!para && !mesmaPessoa && !reatribuir.isPending;

    return (
        <ModalOverlay isOpen={isOpen} isDismissable={!reatribuir.isPending} onOpenChange={(open) => !open && onClose()}>
            <Modal>
                <Dialog>
                    <div className="w-full max-w-[440px] overflow-hidden rounded-2xl bg-primary shadow-xl">
                        <div className="flex flex-col gap-4 px-4 pt-5 sm:px-6 sm:pt-6">
                            <FeaturedIcon icon={Shuffle01} theme="light" color="brand" size="md" />
                            <div className="flex flex-col gap-1">
                                <AriaHeading slot="title" className="text-md font-semibold text-primary">
                                    Reatribuir OS do dia
                                </AriaHeading>
                                <p className="text-sm text-tertiary">
                                    Passa as ordens de serviço de hoje de um mecânico para outro. O novo responsável recebe o aviso.
                                </p>
                            </div>

                            {elegiveis.length < 2 ? (
                                <p className="rounded-lg bg-secondary p-3 text-sm text-tertiary">
                                    É preciso ter pelo menos dois mecânicos ou auxiliares ativos na equipe para reatribuir.
                                </p>
                            ) : (
                                <div className="flex flex-col gap-4">
                                    <Select label="De" options={opcoes} value={de} onChange={setDe} placeholder="Quem está hoje" isRequired />
                                    <Select
                                        label="Para"
                                        options={opcoes.filter((o) => o.id !== de)}
                                        value={para}
                                        onChange={setPara}
                                        placeholder="Quem assume"
                                        isRequired
                                        hint={mesmaPessoa ? "Escolha uma pessoa diferente." : undefined}
                                        isInvalid={mesmaPessoa}
                                    />
                                </div>
                            )}

                            {erro && (
                                <p role="alert" className="text-sm text-error-primary">
                                    {erro}
                                </p>
                            )}
                        </div>

                        <div className="mt-6 grid grid-cols-2 gap-3 border-t border-secondary p-4 sm:px-6">
                            <Button color="secondary" size="lg" className="min-h-11" isDisabled={reatribuir.isPending} onClick={onClose}>
                                Cancelar
                            </Button>
                            <Button
                                size="lg"
                                className="min-h-11"
                                isDisabled={!podeEnviar}
                                isLoading={reatribuir.isPending}
                                showTextWhileLoading
                                onClick={() => {
                                    setErro(null);
                                    reatribuir.mutate();
                                }}
                            >
                                Reatribuir
                            </Button>
                        </div>
                    </div>
                </Dialog>
            </Modal>
        </ModalOverlay>
    );
}
