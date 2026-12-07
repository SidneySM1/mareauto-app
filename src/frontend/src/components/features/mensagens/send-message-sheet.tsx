// "Enviar mensagem" (TELAS §3.6 cabeçalho da OS e §3.14 ficha do cliente; MSG-12).
// Usado por OUTROS módulos (`os` e `clientes`), então o contrato é só de dados: ids, telefone e
// rótulo do destinatário — nada de entidade de outro dono.
//
//   <SendMessageSheet open={aberto} onClose={fechar} clienteId={os.cliente.id}
//                     destinatario={{ nome: os.cliente.nome, telefone: os.cliente.telefoneMascarado }}
//                     osId={os.id} onEnviada={() => refetch()} />
//
// Nada sai sem clique: "Redigir com IA" devolve prévia editável (IA-03).
import { useEffect, useMemo, useState } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { Stars01 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { Select } from "@/components/base/select/select";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { MessagePreview } from "@/components/shared/message-preview";
import { errorMessage } from "@/lib/api";
import { type ObjetivoDeMensagem, iaApi } from "@/lib/api/ia";
import { mensagensApi } from "@/lib/api/mensagens";
import { useAuth } from "@/lib/auth";
import { AI_DRAFT_GOALS } from "@/lib/labels/mensagens";
import { notify } from "@/lib/notify";

const MAX = 1000;

/** Quem recebe. `telefone` só para exibir (já mascarado por quem chama, quando for o caso). */
export interface DestinatarioMensagem {
    nome: string;
    telefone?: string | null;
    /** Contato de PJ que recebe mensagens, quando houver mais de um. */
    contatoId?: string;
}

export interface SendMessageSheetProps {
    open: boolean;
    onClose: () => void;
    /** Cliente destinatário (obrigatório: toda mensagem avulsa é para um cliente). */
    clienteId: string;
    destinatario: DestinatarioMensagem;
    /** Outros contatos (PJ) para escolher no Select. */
    contatos?: DestinatarioMensagem[];
    /** Vincula a mensagem à OS (aparece na aba Mensagens dela). */
    osId?: string;
    /** Texto inicial (ex.: prévia do Radar). */
    textoInicial?: string;
    onEnviada?: (id: string) => void;
}

export function SendMessageSheet({ open, onClose, clienteId, destinatario, contatos, osId, textoInicial, onEnviada }: SendMessageSheetProps) {
    const { tenant, can } = useAuth();
    const queryClient = useQueryClient();

    const [texto, setTexto] = useState(textoInicial ?? "");
    const [objetivo, setObjetivo] = useState("livre");
    const [paraId, setParaId] = useState<string>("principal");
    const [enviando, setEnviando] = useState(false);
    const [redigindo, setRedigindo] = useState(false);
    const [erro, setErro] = useState<string | null>(null);
    // Uma chave por abertura: toque duplo em "Enviar" não cria duas mensagens (API §0).
    const [idempotencia, setIdempotencia] = useState(() => crypto.randomUUID());

    useEffect(() => {
        if (!open) return;
        setTexto(textoInicial ?? "");
        setErro(null);
        setParaId("principal");
        setIdempotencia(crypto.randomUUID());
    }, [open, textoInicial]);

    const opcoesDeContato = useMemo(
        () => [
            { id: "principal", label: destinatario.nome, supportingText: destinatario.telefone ?? undefined },
            ...(contatos ?? []).map((c, i) => ({ id: c.contatoId ?? `contato-${i}`, label: c.nome, supportingText: c.telefone ?? undefined })),
        ],
        [destinatario, contatos],
    );

    const escolhido = paraId === "principal" ? destinatario : ((contatos ?? []).find((c, i) => (c.contatoId ?? `contato-${i}`) === paraId) ?? destinatario);
    const podeEnviar = can("mensagens.enviar_avulsa");
    const excedeu = texto.length > MAX;

    const redigir = async () => {
        setRedigindo(true);
        setErro(null);
        try {
            // `iaApi.mensagem` (IA-03, API §14.1) e não a rota antiga de `mensagens`: esta VALIDA a
            // resposta do modelo (sem link, sem preço, no máximo 2 emojis, com o primeiro nome) e
            // cai num texto determinístico quando a validação falha. A antiga devolvia o texto cru,
            // e um link inventado chegava aqui — nesta prévia, a um clique de ser enviado.
            if (!osId) return;
            const r = await iaApi.mensagem(osId, {
                objetivo: objetivo as ObjetivoDeMensagem,
                instrucao: texto.trim() || undefined,
            });
            setTexto(r.mensagem);
            if (r.fallback) notify.warning("Rascunho pelo modelo", "A IA não está disponível agora. Revise o texto antes de enviar.");
            else notify.success("Rascunho pronto", "Revise e ajuste antes de enviar.");
        } catch (e) {
            setErro(errorMessage(e));
        } finally {
            setRedigindo(false);
        }
    };

    const enviar = async () => {
        setEnviando(true);
        setErro(null);
        try {
            const r = await mensagensApi.avulsa({ clienteId, texto: texto.trim(), osId }, idempotencia);
            // A mensagem entra na FILA: fora da janela de 08–20 ela sai depois, e isso precisa ficar claro.
            const agendada = new Date(r.agendadaPara);
            const atrasada = agendada.getTime() - Date.now() > 60_000;
            notify.success(
                atrasada ? "Mensagem agendada" : "Mensagem na fila de envio",
                atrasada
                    ? `Sai às ${agendada.toLocaleTimeString("pt-BR", { hour: "2-digit", minute: "2-digit" })} (fora da janela de envio agora).`
                    : "Você acompanha o envio em Mensagens › Fila.",
            );
            queryClient.invalidateQueries({ queryKey: ["mensagens", tenant?.id ?? null] });
            onEnviada?.(r.id);
            onClose();
        } catch (e) {
            setErro(errorMessage(e));
        } finally {
            setEnviando(false);
        }
    };

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            isDismissable={!enviando}
            title="Enviar mensagem"
            description="O texto entra na fila e respeita a janela de envio e o consentimento do cliente."
            footer={
                <div className="flex gap-3">
                    <Button color="secondary" size="lg" onClick={onClose} isDisabled={enviando} className="flex-1">
                        Cancelar
                    </Button>
                    <Button size="lg" onClick={enviar} isLoading={enviando} isDisabled={!podeEnviar || texto.trim().length === 0 || excedeu} className="flex-1">
                        Enviar
                    </Button>
                </div>
            }
        >
            <div className="flex flex-col gap-4 py-1">
                {(contatos?.length ?? 0) > 0 ? (
                    <Select label="Para" options={opcoesDeContato} value={paraId} onChange={setParaId} />
                ) : (
                    <div className="rounded-lg bg-secondary px-3 py-2.5">
                        <p className="text-sm font-medium text-primary">{escolhido.nome}</p>
                        {escolhido.telefone && <p className="text-xs text-tertiary">{escolhido.telefone}</p>}
                    </div>
                )}

                {/* A IA escreve a partir do contexto da OS (veículo, status, itens do orçamento).
                    Sem OS não há do que escrever, então o bloco sai inteiro em vez de oferecer um
                    botão que devolveria texto genérico. */}
                {osId && (
                    <div className="flex flex-col gap-2 sm:flex-row sm:items-end">
                        <div className="flex-1">
                            <Select label="Objetivo" options={AI_DRAFT_GOALS} value={objetivo} onChange={setObjetivo} size="sm" />
                        </div>
                        <Button color="secondary" size="md" iconLeading={Stars01} onClick={redigir} isLoading={redigindo}>
                            Redigir com IA
                        </Button>
                    </div>
                )}

                <MessagePreview
                    label="Mensagem"
                    value={texto}
                    onChange={setTexto}
                    maxLength={MAX}
                    recipient={escolhido.nome}
                    isInvalid={excedeu}
                    autoFocus
                    hint={excedeu ? `Passou de ${MAX} caracteres. Encurte o texto.` : "Revise antes de enviar: nada sai sem o seu clique."}
                />

                {!podeEnviar && <p className="text-sm text-tertiary">Você não tem permissão para enviar mensagens avulsas.</p>}

                {erro && (
                    <p role="alert" className="text-sm text-error-primary">
                        {erro}
                    </p>
                )}
            </div>
        </BottomSheet>
    );
}
