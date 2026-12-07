// "+ Lembrete" (LEM-02; API §13 `POST /api/lembretes`): lembrete livre com cliente, data, canal,
// texto e responsável.
//
// Só o tipo `Custom` nasce por aqui. Os outros nove tipos são gerados pelos jobs, cada um com a
// própria chave de dedupe — criar um deles na mão furaria justamente a trava que impede mensagem
// repetida no WhatsApp do cliente. O formulário nem oferece a escolha de tipo, por isso.
//
// O texto é escrito dentro do `MessagePreview`, no balão de WhatsApp: quem escreve vê o que o
// cliente vai ver. Escolher "Só tarefa interna" dispensa o texto — é um recado para a equipe.
import { useEffect, useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Button } from "@/components/base/buttons/button";
import { Checkbox } from "@/components/base/checkbox/checkbox";
import { Select } from "@/components/base/select/select";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { DateChips, toLocalDateString } from "@/components/shared/date-chips";
import { CustomerLookup, type ClienteSelecionado } from "@/components/features/clientes/customer-lookup";
import { MessagePreview } from "@/components/shared/message-preview";
import { errorMessage } from "@/lib/api";
import type { ReminderChannel } from "@/lib/api/types";
import { lembretesApi, lembretesKeys } from "@/lib/api/lembretes";
import { useAuth } from "@/lib/auth";
import { MAX_MENSAGEM_DE_LEMBRETE, REMINDER_CHANNEL_OPTIONS } from "@/lib/labels/lembretes";
import { notify } from "@/lib/notify";

export interface NovoLembreteSheetProps {
    open: boolean;
    onClose: () => void;
    /** Pré-seleciona o cliente (ficha do cliente). */
    clienteId?: string | null;
    clienteNome?: string | null;
    /** Pré-seleciona o veículo (ficha do veículo). */
    veiculoId?: string | null;
}

export function NovoLembreteSheet({ open, onClose, clienteId, clienteNome, veiculoId }: NovoLembreteSheetProps) {
    const { tenant, user } = useAuth();
    const queryClient = useQueryClient();

    const [cliente, setCliente] = useState<{ id: string; nome: string } | null>(null);
    const [data, setData] = useState<string | null>(null);
    const [canal, setCanal] = useState<ReminderChannel>("WhatsApp");
    const [mensagem, setMensagem] = useState("");
    const [minhaTarefa, setMinhaTarefa] = useState(true);

    // Reabrir a folha não pode herdar o rascunho anterior: é o caminho mais curto para mandar a
    // mensagem de um cliente para outro.
    useEffect(() => {
        if (!open) return;
        setCliente(clienteId ? { id: clienteId, nome: clienteNome ?? "cliente" } : null);
        setData(toLocalDateString(new Date()));
        setCanal("WhatsApp");
        setMensagem("");
        setMinhaTarefa(true);
    }, [open, clienteId, clienteNome]);

    const criar = useMutation({
        mutationFn: () =>
            lembretesApi.criar({
                clienteId: cliente!.id,
                veiculoId: veiculoId ?? null,
                vencimento: data,
                canal,
                mensagem: mensagem.trim() || null,
                responsavelId: minhaTarefa ? (user?.id ?? null) : null,
            }),
        onSuccess: (novo) => {
            queryClient.invalidateQueries({ queryKey: lembretesKeys.todas(tenant?.id) });
            notify.success("Lembrete criado", `${novo.tipoRotulo} · ${novo.vencimentoRotulo}`);
            onClose();
        },
        onError: (e) => notify.warning("Não deu para criar o lembrete", errorMessage(e)),
    });

    const falaComOCliente = canal === "WhatsApp" || canal === "Both";
    const textoOk = !falaComOCliente || mensagem.trim().length >= 3;
    const podeCriar = !!cliente && !!data && textoOk && !criar.isPending;

    function escolherCliente(selecionado: ClienteSelecionado) {
        setCliente({ id: selecionado.id, nome: selecionado.nome });
    }

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            title="Novo lembrete"
            description="Um contato para fazer num dia combinado — com ou sem mensagem ao cliente."
            isDismissable={!criar.isPending}
            footer={
                <div className="grid grid-cols-2 gap-3">
                    <Button color="secondary" size="lg" className="min-h-11" isDisabled={criar.isPending} onClick={onClose}>
                        Cancelar
                    </Button>
                    <Button
                        color="primary"
                        size="lg"
                        className="min-h-11"
                        isDisabled={!podeCriar}
                        isLoading={criar.isPending}
                        showTextWhileLoading
                        onClick={() => criar.mutate()}
                    >
                        Criar lembrete
                    </Button>
                </div>
            }
        >
            <div className="flex flex-col gap-5">
                {cliente ? (
                    <div className="flex items-center justify-between gap-3 rounded-xl bg-secondary p-3">
                        <div className="flex min-w-0 flex-col">
                            <span className="text-xs text-tertiary">Cliente</span>
                            <span className="truncate text-md font-medium text-primary">{cliente.nome}</span>
                        </div>
                        {!clienteId && (
                            <Button size="sm" color="link-gray" className="min-h-11" onClick={() => setCliente(null)}>
                                Trocar
                            </Button>
                        )}
                    </div>
                ) : (
                    <CustomerLookup onSelect={escolherCliente} autoFocus label="Telefone do cliente" />
                )}

                <div className="flex flex-col gap-2">
                    <span className="text-sm font-medium text-secondary">Quando lembrar</span>
                    <DateChips value={data} onChange={setData} aria-label="Dia do lembrete" />
                </div>

                <Select
                    label="Canal"
                    value={canal}
                    onChange={(v) => setCanal(v as ReminderChannel)}
                    options={REMINDER_CHANNEL_OPTIONS.map((o) => ({ id: o.id, label: o.label, supportingText: o.supportingText }))}
                    hint={
                        falaComOCliente
                            ? "O envio respeita o consentimento do cliente e a janela de horário da oficina."
                            : "Nada é enviado: o lembrete fica só na fila da equipe."
                    }
                />

                {falaComOCliente ? (
                    <MessagePreview
                        value={mensagem}
                        onChange={setMensagem}
                        maxLength={MAX_MENSAGEM_DE_LEMBRETE}
                        label="Mensagem ao cliente"
                        recipient={cliente?.nome ?? undefined}
                        placeholder="Ex.: A peça do seu Civic chegou. Quer agendar para esta semana?"
                        isDisabled={criar.isPending}
                        isInvalid={mensagem.length > 0 && !textoOk}
                        hint={!textoOk && mensagem.length > 0 ? "Escreva pelo menos três letras." : undefined}
                    />
                ) : (
                    <MessagePreview
                        value={mensagem}
                        onChange={setMensagem}
                        maxLength={MAX_MENSAGEM_DE_LEMBRETE}
                        label="Anotação para a equipe (opcional)"
                        placeholder="Ex.: ligar para confirmar se ainda quer o serviço."
                        isDisabled={criar.isPending}
                    />
                )}

                <Checkbox
                    label="Atribuir a mim"
                    hint="Sem isso, qualquer pessoa da recepção pode tratar o lembrete."
                    isSelected={minhaTarefa}
                    isDisabled={criar.isPending || !user?.id}
                    onChange={setMinhaTarefa}
                />

                {criar.isError && (
                    <p role="alert" className="text-sm text-error-primary">
                        {errorMessage(criar.error, "Não deu para criar. Tente de novo.")}
                    </p>
                )}
            </div>
        </BottomSheet>
    );
}
