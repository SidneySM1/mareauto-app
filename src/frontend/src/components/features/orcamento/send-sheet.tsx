// "Enviar para aprovação" (TELAS §3.7; API §8 `POST …/enviar`). Folha com destinatário, validade
// (3/7/15 dias), prévia editável da mensagem e o botão de envio fixo no rodapé no mobile.
//
// A prévia é EDITÁVEL de propósito: o template semeado serve para 90 % dos casos, e no outros 10 % a
// Recepção quer escrever à mão. Texto editado vai como mensagem pronta e ignora o template
// (NOTIFICACOES §3, chave `_texto`).
//
// A mesma folha serve ao "Enviar round" (RN-14): muda só o título e o texto padrão.
import { useEffect, useMemo, useState } from "react";
import { Send01 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { ChipGroup } from "@/components/shared/chip-group";
import { MessagePreview } from "@/components/shared/message-preview";
import { PhoneInput } from "@/components/shared/phone-input";
import type { EnviarInput } from "@/lib/api/orcamento";
import type { ClienteResumo } from "@/lib/api/types";
import { VALIDADES_SUGERIDAS } from "@/lib/labels/orcamento";
import { formatPhone } from "@/utils/phone";

export interface SendSheetProps {
    open: boolean;
    onClose: () => void;
    /** `round` muda o texto e não pede validade (o round usa o mesmo link e a mesma validade). */
    modo?: "orcamento" | "round";
    cliente?: ClienteResumo | null;
    veiculoModelo?: string | null;
    total: number;
    validadePadraoDias?: number;
    /** Texto inicial da prévia; sem ele a folha monta uma sugestão. */
    mensagemSugerida?: string;
    isSending?: boolean;
    onSend: (input: EnviarInput) => void;
}

const VALIDADES = VALIDADES_SUGERIDAS.map((dias) => ({ id: String(dias), label: `${dias} dias` }));

function moeda(valor: number) {
    return valor.toLocaleString("pt-BR", { style: "currency", currency: "BRL" });
}

export function SendSheet({
    open,
    onClose,
    modo = "orcamento",
    cliente,
    veiculoModelo,
    total,
    validadePadraoDias = 7,
    mensagemSugerida,
    isSending,
    onSend,
}: SendSheetProps) {
    const ehRound = modo === "round";
    const padrao = useMemo(() => {
        if (mensagemSugerida) return mensagemSugerida;
        const nome = cliente?.nome?.split(" ")[0] ?? "Olá";
        const veiculo = veiculoModelo ? `seu ${veiculoModelo}` : "seu veículo";
        return ehRound
            ? `${nome}, durante o serviço no ${veiculo} encontramos um item novo (${moeda(total)}). Pode conferir e autorizar pelo link?`
            : `${nome}, o orçamento do ${veiculo} ficou em ${moeda(total)}. Veja os itens e aprove o que desejar, item por item.`;
    }, [mensagemSugerida, cliente?.nome, veiculoModelo, total, ehRound]);

    const [telefone, setTelefone] = useState("");
    const [validade, setValidade] = useState(String(validadePadraoDias));
    const [mensagem, setMensagem] = useState(padrao);

    // Reabrir a folha recomeça do padrão: a conversa anterior não vale para o envio de agora.
    useEffect(() => {
        if (!open) return;
        setMensagem(padrao);
        setTelefone("");
        setValidade(String(validadePadraoDias));
    }, [open, padrao, validadePadraoDias]);

    const destinoCadastrado = cliente?.telefone ?? cliente?.telefoneMascarado ?? null;

    function enviar() {
        onSend({
            validadeDias: ehRound ? undefined : Number(validade) || validadePadraoDias,
            destinatario: telefone.trim() ? { telefone: telefone.replace(/\D/g, "") } : undefined,
            mensagem: mensagem.trim() === padrao.trim() ? undefined : mensagem.trim(),
        });
    }

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            isDismissable={!isSending}
            size="tall"
            title={ehRound ? "Pedir autorização do item novo" : "Enviar orçamento para aprovação"}
            description={
                ehRound
                    ? "O cliente recebe pelo MESMO link do acompanhamento e decide item por item."
                    : "O cliente recebe um link e aprova, recusa ou adia cada item."
            }
            footer={
                <div className="flex flex-col gap-2 sm:flex-row sm:justify-end">
                    <Button color="secondary" size="lg" isDisabled={isSending} onClick={onClose} className="sm:order-1">
                        Cancelar
                    </Button>
                    <Button
                        size="lg"
                        iconLeading={Send01}
                        isLoading={isSending}
                        showTextWhileLoading
                        onClick={enviar}
                        className="sm:order-2"
                    >
                        Enviar {moeda(total)}
                    </Button>
                </div>
            }
        >
            <div className="flex flex-col gap-5">
                <PhoneInput
                    label="Enviar para"
                    value={telefone}
                    onChange={(_, raw) => setTelefone(raw)}
                    placeholder={destinoCadastrado ? formatPhone(destinoCadastrado) : "(85) 99999-0000"}
                    hint="Deixe em branco para usar o telefone do cadastro do cliente."
                    isDisabled={isSending}
                />

                {!ehRound && (
                    <div className="flex flex-col gap-2">
                        <span className="text-sm font-medium text-secondary">Validade do orçamento</span>
                        <ChipGroup
                            aria-label="Validade do orçamento"
                            options={VALIDADES}
                            value={validade}
                            onChange={(id) => setValidade(id ?? String(validadePadraoDias))}
                            allowEmpty={false}
                        />
                        <p className="text-xs text-tertiary">
                            Depois disso o orçamento vence e a oficina é avisada para renovar ou refazer.
                        </p>
                    </div>
                )}

                <MessagePreview
                    label="Mensagem"
                    value={mensagem}
                    onChange={setMensagem}
                    recipient={cliente?.nome ?? undefined}
                    hint="O link de aprovação é acrescentado automaticamente pela oficina."
                />
            </div>
        </BottomSheet>
    );
}
