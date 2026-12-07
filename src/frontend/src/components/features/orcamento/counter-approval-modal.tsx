// "Aprovar no balcão" (TELAS §3.7; API §8 `POST …/aprovar-no-balcao`). O cliente está na recepção:
// a tela mostra a MESMA lista que ele veria no link público, ele escolhe item a item, digita o nome,
// aceita o termo e assina na tela.
//
// Duas regras do domínio aparecem aqui, não só no servidor:
//   · desmarcar item de SEGURANÇA abre a confirmação explícita de RN-17, e a frase confirmada vai no
//     hash do aceite;
//   · recusar tudo exige motivo (chips de `RejectReasonChips`).
// O servidor valida as duas de novo — isto aqui é para a pessoa entender, não para confiar no front.
import { useEffect, useMemo, useState } from "react";
import { AlertTriangle, CheckCircle } from "@untitledui/icons";
import { Dialog, Modal, ModalOverlay } from "@/components/application/modals/modal";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Checkbox } from "@/components/base/checkbox/checkbox";
import { Input } from "@/components/base/input/input";
import { SignaturePad } from "@/components/shared/signature-pad";
import { RejectReasonChips } from "@/components/features/orcamento/reject-reason-chips";
import type { AprovacaoNoBalcaoInput, ItemDoOrcamento } from "@/lib/api/orcamento";
import type { QuoteRejectionReason } from "@/lib/api/types";
import { URGENCY_COLORS, URGENCY_HINTS } from "@/lib/labels/orcamento";
import { cx } from "@/utils/cx";
import { formatMoney } from "@/utils/money";

export interface CounterApprovalModalProps {
    open: boolean;
    onClose: () => void;
    /** Itens que o cliente pode decidir (pendentes do round atual). */
    itens: ItemDoOrcamento[];
    nomeSugerido?: string | null;
    consentimentoTexto?: string;
    textoConfirmacaoSeguranca?: string;
    isSaving?: boolean;
    onConfirm: (input: AprovacaoNoBalcaoInput) => void;
}

const CONSENTIMENTO_PADRAO =
    "Li e autorizo a execução dos itens que selecionei neste orçamento, com os valores apresentados.";
const CONFIRMACAO_SEGURANCA_PADRAO = "Entendo que este item é de segurança e optei por não autorizá-lo agora.";

export function CounterApprovalModal({
    open,
    onClose,
    itens,
    nomeSugerido,
    consentimentoTexto = CONSENTIMENTO_PADRAO,
    textoConfirmacaoSeguranca = CONFIRMACAO_SEGURANCA_PADRAO,
    isSaving,
    onConfirm,
}: CounterApprovalModalProps) {
    const [aprovados, setAprovados] = useState<Set<string>>(new Set());
    const [confirmados, setConfirmados] = useState<Set<string>>(new Set());
    const [nome, setNome] = useState(nomeSugerido ?? "");
    const [aceite, setAceite] = useState(false);
    const [assinatura, setAssinatura] = useState<string | null>(null);
    const [motivo, setMotivo] = useState<QuoteRejectionReason | null>(null);
    const [observacao, setObservacao] = useState("");
    const [tentou, setTentou] = useState(false);

    // Abrir o modal recomeça do zero, com tudo marcado (o caminho comum é aprovar).
    useEffect(() => {
        if (!open) return;
        setAprovados(new Set(itens.map((i) => i.id)));
        setConfirmados(new Set());
        setNome(nomeSugerido ?? "");
        setAceite(false);
        setAssinatura(null);
        setMotivo(null);
        setObservacao("");
        setTentou(false);
    }, [open, itens, nomeSugerido]);

    const totalSelecionado = useMemo(
        () => itens.filter((i) => aprovados.has(i.id)).reduce((soma, i) => soma + i.total, 0),
        [itens, aprovados],
    );

    const recusaTotal = aprovados.size === 0;
    const segurancaRecusadaSemConfirmar = itens.some(
        (i) => i.urgencia === "Safety" && !aprovados.has(i.id) && !confirmados.has(i.id),
    );

    function alternar(item: ItemDoOrcamento) {
        setAprovados((atual) => {
            const proximo = new Set(atual);
            if (proximo.has(item.id)) proximo.delete(item.id);
            else {
                proximo.add(item.id);
                // Voltar a aprovar limpa a confirmação de segurança: ela só vale para a recusa.
                setConfirmados((c) => {
                    const sem = new Set(c);
                    sem.delete(item.id);
                    return sem;
                });
            }
            return proximo;
        });
    }

    function confirmarSeguranca(itemId: string, confirmou: boolean) {
        setConfirmados((atual) => {
            const proximo = new Set(atual);
            if (confirmou) proximo.add(itemId);
            else proximo.delete(itemId);
            return proximo;
        });
    }

    const podeConfirmar =
        nome.trim().length >= 2 && aceite && !!assinatura && !segurancaRecusadaSemConfirmar && (!recusaTotal || !!motivo);

    function confirmar() {
        setTentou(true);
        if (!podeConfirmar) return;

        onConfirm({
            decisoes: itens.map((i) => ({
                itemId: i.id,
                status: aprovados.has(i.id) ? "Approved" : "Rejected",
                confirmacaoSeguranca: confirmados.has(i.id),
            })),
            confirmacaoSegurancaItens: [...confirmados],
            nome: nome.trim(),
            aceiteTermo: aceite,
            assinaturaBase64: assinatura,
            motivoRecusaTotal: recusaTotal ? motivo : null,
            observacaoRecusa: recusaTotal && observacao.trim() ? observacao.trim() : null,
        });
    }

    return (
        <ModalOverlay isOpen={open} isDismissable={!isSaving} onOpenChange={(aberto) => !aberto && onClose()}>
            <Modal>
                <Dialog>
                    <div className="flex max-h-[90dvh] w-full max-w-[560px] flex-col overflow-hidden rounded-2xl bg-primary shadow-xl">
                        <header className="flex flex-col gap-1 border-b border-secondary px-4 py-4 sm:px-6">
                            <h2 className="text-lg font-semibold text-primary">Aprovar no balcão</h2>
                            <p className="text-sm text-tertiary">
                                Mostre esta tela ao cliente: ele escolhe os itens, confere o valor e assina aqui.
                            </p>
                        </header>

                        <div className="flex-1 overflow-y-auto px-4 py-4 sm:px-6">
                            <ul className="flex flex-col gap-2">
                                {itens.map((item) => {
                                    const marcado = aprovados.has(item.id);
                                    const precisaConfirmar = item.urgencia === "Safety" && !marcado;
                                    return (
                                        <li
                                            key={item.id}
                                            className={cx(
                                                "rounded-xl p-3 ring-1 ring-inset",
                                                marcado ? "bg-brand-primary ring-brand" : "bg-primary ring-secondary",
                                            )}
                                        >
                                            <Checkbox
                                                size="md"
                                                isSelected={marcado}
                                                onChange={() => alternar(item)}
                                                label={
                                                    <span className="flex flex-col gap-1">
                                                        <span className="flex flex-wrap items-center gap-2">
                                                            <span className="text-sm font-medium text-primary">{item.descricao}</span>
                                                            <Badge size="sm" color={URGENCY_COLORS[item.urgencia]}>
                                                                {item.urgenciaRotulo}
                                                            </Badge>
                                                        </span>
                                                        <span className="text-sm font-semibold text-primary tabular-nums">
                                                            {formatMoney(item.total)}
                                                        </span>
                                                    </span>
                                                }
                                                hint={item.explicacao ?? URGENCY_HINTS[item.urgencia]}
                                            />

                                            {precisaConfirmar && (
                                                <div className="mt-3 rounded-lg bg-error-primary p-3">
                                                    <Checkbox
                                                        size="md"
                                                        isSelected={confirmados.has(item.id)}
                                                        onChange={(v) => confirmarSeguranca(item.id, v)}
                                                        label={
                                                            <span className="flex items-start gap-2 text-sm text-error-primary">
                                                                <AlertTriangle className="mt-0.5 size-4 shrink-0" />
                                                                {textoConfirmacaoSeguranca}
                                                            </span>
                                                        }
                                                    />
                                                </div>
                                            )}
                                        </li>
                                    );
                                })}
                            </ul>

                            {recusaTotal && (
                                <div className="mt-4 border-t border-secondary pt-4">
                                    <RejectReasonChips
                                        value={motivo}
                                        onChange={setMotivo}
                                        observacao={observacao}
                                        onObservacaoChange={setObservacao}
                                        isInvalid={tentou}
                                        isDisabled={isSaving}
                                    />
                                </div>
                            )}

                            <div className="mt-4 flex flex-col gap-4 border-t border-secondary pt-4">
                                <Input
                                    label="Nome de quem autoriza"
                                    isRequired
                                    value={nome}
                                    onChange={setNome}
                                    placeholder="Nome completo"
                                    isInvalid={tentou && nome.trim().length < 2}
                                    hint={tentou && nome.trim().length < 2 ? "Escreva o nome de quem está autorizando." : undefined}
                                />

                                <Checkbox
                                    size="md"
                                    isSelected={aceite}
                                    onChange={setAceite}
                                    label={<span className="text-sm text-secondary">{consentimentoTexto}</span>}
                                />

                                <SignaturePad
                                    label="Assinatura do cliente"
                                    onChange={setAssinatura}
                                    isDisabled={isSaving}
                                    hint={tentou && !assinatura ? "Peça para o cliente assinar na tela." : "Assine com o dedo ou o mouse."}
                                />
                            </div>
                        </div>

                        <footer className="flex flex-col gap-3 border-t border-secondary px-4 py-4 sm:flex-row sm:items-center sm:justify-between sm:px-6">
                            <div className="flex flex-col">
                                <span className="text-xs text-tertiary">{recusaTotal ? "Nada selecionado" : "Total selecionado"}</span>
                                <span className="text-lg font-semibold text-primary tabular-nums">{formatMoney(totalSelecionado)}</span>
                            </div>
                            <div className="flex flex-col gap-2 sm:flex-row">
                                <Button color="secondary" size="lg" isDisabled={isSaving} onClick={onClose} className="sm:order-1">
                                    Cancelar
                                </Button>
                                <Button
                                    size="lg"
                                    iconLeading={CheckCircle}
                                    isLoading={isSaving}
                                    showTextWhileLoading
                                    onClick={confirmar}
                                    className="sm:order-2"
                                >
                                    {recusaTotal ? "Registrar recusa" : "Registrar aprovação"}
                                </Button>
                            </div>
                        </footer>
                    </div>
                </Dialog>
            </Modal>
        </ModalOverlay>
    );
}
