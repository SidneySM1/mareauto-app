// Contato adicional do cliente (CLI-02) — quem responde pela frota, a esposa, o motorista.
// `recebeMensagens` é o campo que importa: é ele que faz a mensagem da oficina chegar a esta pessoa
// em vez do telefone do cliente.
import { type FormEvent, useEffect, useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Toggle } from "@/components/base/toggle/toggle";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { PhoneInput } from "@/components/shared/phone-input";
import { ApiError, errorMessage } from "@/lib/api";
import { type ContatoCliente, clientesApi } from "@/lib/api/clientes";
import { useAuth } from "@/lib/auth";
import { notify } from "@/lib/notify";

export interface ContatoFormSheetProps {
    open: boolean;
    onClose: () => void;
    clienteId: string;
    /** Com contato = edição; null = novo. */
    contato?: ContatoCliente | null;
}

export function ContatoFormSheet({ open, onClose, clienteId, contato }: ContatoFormSheetProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();
    const edicao = !!contato;

    const [nome, setNome] = useState("");
    const [telefone, setTelefone] = useState<string | null>(null);
    const [relacao, setRelacao] = useState("");
    const [email, setEmail] = useState("");
    const [recebeMensagens, setRecebeMensagens] = useState(true);
    const [principal, setPrincipal] = useState(false);
    const [fields, setFields] = useState<Record<string, string>>({});
    const [erro, setErro] = useState<string | null>(null);

    useEffect(() => {
        if (!open) return;
        setNome(contato?.nome ?? "");
        setTelefone(contato?.telefone ?? null);
        setRelacao(contato?.relacao ?? "");
        setEmail(contato?.email ?? "");
        setRecebeMensagens(contato?.recebeMensagens ?? true);
        setPrincipal(contato?.principal ?? false);
        setFields({});
        setErro(null);
    }, [open, contato]);

    const salvar = useMutation({
        mutationFn: () => {
            const payload = {
                nome: nome.trim(),
                telefone: telefone ?? "",
                relacao: relacao.trim() || null,
                email: email.trim() || null,
                recebeMensagens,
                principal,
            };
            return contato ? clientesApi.atualizarContato(clienteId, contato.id, payload) : clientesApi.criarContato(clienteId, payload).then(() => undefined);
        },
        onSuccess: () => {
            notify.success(edicao ? "Contato atualizado" : "Contato adicionado", nome.trim());
            queryClient.invalidateQueries({ queryKey: ["clientes", tenant?.id ?? null] });
            onClose();
        },
        onError: (e) => {
            if (e instanceof ApiError) setFields(e.fields ?? {});
            setErro(errorMessage(e, "Não deu para salvar o contato."));
        },
    });

    function enviar(event?: FormEvent) {
        event?.preventDefault();
        const locais: Record<string, string> = {};
        if (nome.trim().length < 2) locais.nome = "Informe o nome do contato.";
        if (!telefone) locais.telefone = "Informe um telefone válido com DDD.";
        setFields(locais);
        setErro(null);
        if (Object.keys(locais).length === 0) salvar.mutate();
    }

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            title={edicao ? "Editar contato" : "Novo contato"}
            isDismissable={!salvar.isPending}
            footer={
                <div className="flex flex-col gap-2 sm:flex-row sm:justify-end">
                    <Button color="secondary" size="lg" className="min-h-11" onClick={onClose} isDisabled={salvar.isPending}>
                        Cancelar
                    </Button>
                    <Button size="lg" className="min-h-11" onClick={() => enviar()} isLoading={salvar.isPending} showTextWhileLoading>
                        Salvar
                    </Button>
                </div>
            }
        >
            <form onSubmit={enviar} noValidate className="flex flex-col gap-5 pb-4">
                <Input
                    label="Nome"
                    size="md"
                    placeholder="Nome de quem fala pela empresa"
                    value={nome}
                    onChange={setNome}
                    isRequired
                    isInvalid={!!fields.nome}
                    hint={fields.nome}
                    autoFocus
                />
                <Input
                    label="Função ou relação"
                    size="md"
                    placeholder="Gestor de frota, motorista, esposa…"
                    value={relacao}
                    onChange={setRelacao}
                />
                <PhoneInput value={telefone} onChange={(e164) => setTelefone(e164)} isRequired error={fields.telefone} />
                <Input
                    label="E-mail"
                    type="email"
                    size="md"
                    inputMode="email"
                    placeholder="contato@empresa.com"
                    value={email}
                    onChange={setEmail}
                    isInvalid={!!fields.email}
                    hint={fields.email}
                />
                <Toggle
                    size="sm"
                    switchFirst
                    label="Recebe as mensagens da oficina"
                    hint="Orçamento, carro pronto e entrega vão para este número."
                    isSelected={recebeMensagens}
                    onChange={setRecebeMensagens}
                />
                <Toggle
                    size="sm"
                    switchFirst
                    label="Contato principal"
                    hint="É quem a equipe procura primeiro."
                    isSelected={principal}
                    onChange={setPrincipal}
                />
                {erro && (
                    <p role="alert" className="text-sm text-error-primary">
                        {erro}
                    </p>
                )}
            </form>
        </BottomSheet>
    );
}
