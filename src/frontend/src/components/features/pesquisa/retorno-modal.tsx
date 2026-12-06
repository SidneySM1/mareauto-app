// "Registrar retorno" de uma nota baixa (TELAS §3.23; API §19 `POST /api/pesquisas/{id}/retorno`).
//
// A tarefa que o `survey.low_score` abre só fecha quando alguém de verdade falou com o cliente, então
// o modal pede o que foi combinado — texto curto, que vira o histórico da nota baixa. Quem fez o
// retorno é, por padrão, quem está clicando (o backend assume o `sub` do token).
import { useEffect, useState } from "react";
import { Heading as AriaHeading } from "react-aria-components";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { PhoneCall01 } from "@untitledui/icons";
import { Dialog, Modal, ModalOverlay } from "@/components/application/modals/modal";
import { Button } from "@/components/base/buttons/button";
import { FeaturedIcon } from "@/components/foundations/featured-icon/featured-icon";
import { errorMessage } from "@/lib/api";
import type { PesquisaItem } from "@/lib/api/pesquisas";
import { pesquisasApi } from "@/lib/api/pesquisas";
import { useAuth } from "@/lib/auth";
import { notify } from "@/lib/notify";
import { formatPhone } from "@/utils/phone";

const MAX_NOTAS = 500;

export interface RetornoModalProps {
    /** Pesquisa em retorno; null fecha o modal. */
    pesquisa: PesquisaItem | null;
    isOpen: boolean;
    onClose: () => void;
}

export function RetornoModal({ pesquisa, isOpen, onClose }: RetornoModalProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();
    const [texto, setTexto] = useState("");

    useEffect(() => {
        if (isOpen) setTexto(pesquisa?.retornoNotas ?? "");
    }, [isOpen, pesquisa]);

    const registrar = useMutation({
        mutationFn: () => pesquisasApi.registrarRetorno(pesquisa!.id, { nota: texto.trim() }),
        onSuccess: () => {
            queryClient.invalidateQueries({ queryKey: ["pesquisas", tenant?.id ?? null] });
            notify.success("Retorno registrado.", "A nota baixa sai do destaque.");
            onClose();
        },
    });

    const telefone = pesquisa?.cliente.telefone ?? pesquisa?.cliente.telefoneMascarado;

    return (
        <ModalOverlay isOpen={isOpen} isDismissable={!registrar.isPending} onOpenChange={(aberto) => !aberto && onClose()}>
            <Modal>
                <Dialog>
                    <div className="w-full max-w-[440px] overflow-hidden rounded-2xl bg-primary shadow-xl">
                        <div className="flex flex-col gap-4 px-4 pt-5 sm:px-6 sm:pt-6">
                            <FeaturedIcon icon={PhoneCall01} theme="light" color="warning" size="md" />
                            <div className="flex flex-col gap-1">
                                <AriaHeading slot="title" className="text-md font-semibold text-primary">
                                    Registrar retorno
                                </AriaHeading>
                                {pesquisa && (
                                    <p className="text-sm text-tertiary">
                                        Nota <strong className="text-primary">{pesquisa.nota}</strong> de {pesquisa.cliente.nome}
                                        {pesquisa.osNumero > 0 ? ` na OS #${pesquisa.osNumero}` : ""}
                                        {telefone ? ` · ${formatPhone(telefone)}` : ""}
                                    </p>
                                )}
                            </div>

                            {pesquisa?.comentario && <p className="rounded-lg bg-secondary p-3 text-sm text-secondary italic">“{pesquisa.comentario}”</p>}

                            <div className="flex flex-col gap-1.5">
                                <label htmlFor="retorno-notas" className="text-sm font-medium text-secondary">
                                    O que foi combinado com o cliente?
                                </label>
                                <textarea
                                    id="retorno-notas"
                                    value={texto}
                                    onChange={(evento) => setTexto(evento.target.value.slice(0, MAX_NOTAS))}
                                    rows={3}
                                    maxLength={MAX_NOTAS}
                                    placeholder="Liguei; cliente vai trazer o carro na quinta para revisar o freio."
                                    disabled={registrar.isPending}
                                    className="block w-full resize-none rounded-lg bg-primary px-3 py-2.5 text-md text-primary shadow-xs ring-1 ring-primary outline-hidden ring-inset placeholder:text-placeholder focus:ring-2 focus:ring-brand disabled:bg-disabled_subtle"
                                />
                                <span className="self-end text-xs text-quaternary tabular-nums">
                                    {texto.length}/{MAX_NOTAS}
                                </span>
                            </div>

                            {registrar.isError && (
                                <p role="alert" className="text-sm text-error-primary">
                                    {errorMessage(registrar.error, "Não deu para registrar. Tente de novo.")}
                                </p>
                            )}
                        </div>

                        <div className="mt-6 grid grid-cols-2 gap-3 border-t border-secondary p-4 sm:px-6">
                            <Button color="secondary" size="lg" className="min-h-11" isDisabled={registrar.isPending} onClick={onClose}>
                                Cancelar
                            </Button>
                            <Button
                                size="lg"
                                className="min-h-11"
                                isDisabled={!texto.trim() || registrar.isPending}
                                isLoading={registrar.isPending}
                                showTextWhileLoading
                                onClick={() => registrar.mutate()}
                            >
                                Registrar
                            </Button>
                        </div>
                    </div>
                </Dialog>
            </Modal>
        </ModalOverlay>
    );
}
