// Convidar para a equipe (TELAS §3.25): slideout com nome, e-mail, telefone e papel. Em duas etapas —
// o formulário e, depois do convite criado, o LINK para copiar ou mandar no WhatsApp, porque a oficina
// pode não ter e-mail configurado (EQP-02). Botão principal fixo no rodapé (alvo ≥ 44 px no celular).
import { type FormEvent, useEffect, useState } from "react";
import { Copy01, Link01, Mail01, MessageChatCircle } from "@untitledui/icons";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Drawer } from "@/components/application/drawer/drawer";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { ApiError, errorMessage } from "@/lib/api";
import type { ConviteCriado } from "@/lib/api/equipe";
import { equipeApi } from "@/lib/api/equipe";
import type { UserRole } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { papeisAtribuiveis } from "@/lib/labels/equipe";
import { notify } from "@/lib/notify";
import { copyText } from "@/utils/copy-text";
import { formatPhone, isValidPhone, phoneDigits, toE164, whatsAppLink } from "@/utils/phone";

interface InviteSlideoutProps {
    isOpen: boolean;
    onClose: () => void;
}

const VAZIO = { nome: "", email: "", telefone: "", papel: "Receptionist" as UserRole };

export function InviteSlideout({ isOpen, onClose }: InviteSlideoutProps) {
    const { role, tenant } = useAuth();
    const queryClient = useQueryClient();
    const [form, setForm] = useState(VAZIO);
    const [fields, setFields] = useState<Record<string, string>>({});
    const [erro, setErro] = useState<string | null>(null);
    const [criado, setCriado] = useState<ConviteCriado | null>(null);

    // Reabrir o slideout começa do zero (e não no link do convite anterior).
    useEffect(() => {
        if (isOpen) {
            setForm(VAZIO);
            setFields({});
            setErro(null);
            setCriado(null);
        }
    }, [isOpen]);

    const convidar = useMutation({
        mutationFn: () =>
            equipeApi.convidar({
                nome: form.nome.trim(),
                email: form.email.trim(),
                telefone: form.telefone ? toE164(form.telefone) : null,
                papel: form.papel,
            }),
        onSuccess: (resultado) => {
            queryClient.invalidateQueries({ queryKey: ["equipe", tenant?.id ?? null] });
            setCriado(resultado);
            notify.success("Convite criado", `Envie o link para ${resultado.membro.nome}.`);
        },
        onError: (error) => {
            if (error instanceof ApiError && error.fields) setFields(error.fields);
            setErro(errorMessage(error, "Não deu para criar o convite. Tente de novo."));
        },
    });

    function validar() {
        const novos: Record<string, string> = {};
        if (form.nome.trim().length < 2) novos.nome = "Informe o nome de quem você está convidando.";
        if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(form.email.trim())) novos.email = "Informe um e-mail válido.";
        if (form.telefone && !isValidPhone(form.telefone)) novos.telefone = "Telefone inválido. Use DDD + número.";
        setFields(novos);
        return Object.keys(novos).length === 0;
    }

    function enviar(event: FormEvent) {
        event.preventDefault();
        setErro(null);
        if (validar()) convidar.mutate();
    }

    async function copiarLink() {
        if (!criado) return;
        try {
            await copyText(criado.conviteUrl);
            notify.success("Link copiado", "Cole no WhatsApp ou no e-mail do convidado.");
        } catch {
            notify.warning("Não deu para copiar", "Selecione o link e copie na mão.");
        }
    }

    const whats = criado?.membro.telefone
        ? whatsAppLink(criado.membro.telefone, `Oi, ${criado.membro.nome.split(" ")[0]}! Crie sua senha no Maré Auto: ${criado.conviteUrl}`)
        : null;

    return (
        <Drawer
            isOpen={isOpen}
            onClose={onClose}
            isDismissable={!convidar.isPending}
            title={criado ? "Convite criado" : "Convidar para a equipe"}
            subtitle={
                criado
                    ? "O link vale 7 dias. Quem receber cria a própria senha e já entra."
                    : `Quem você convidar entra como ${tenant?.nome ?? "esta oficina"} e cria a senha pelo link.`
            }
            footer={
                criado ? (
                    <div className="flex flex-col-reverse gap-3 sm:flex-row sm:justify-end">
                        <Button color="secondary" size="lg" className="min-h-11" onClick={onClose}>
                            Fechar
                        </Button>
                        <Button size="lg" className="min-h-11" iconLeading={Copy01} onClick={copiarLink}>
                            Copiar link
                        </Button>
                    </div>
                ) : (
                    <div className="flex flex-col-reverse gap-3 sm:flex-row sm:justify-end">
                        <Button color="secondary" size="lg" className="min-h-11" isDisabled={convidar.isPending} onClick={onClose}>
                            Cancelar
                        </Button>
                        <Button
                            size="lg"
                            className="min-h-11"
                            iconLeading={Mail01}
                            isLoading={convidar.isPending}
                            showTextWhileLoading
                            onClick={() => {
                                setErro(null);
                                if (validar()) convidar.mutate();
                            }}
                        >
                            Criar convite
                        </Button>
                    </div>
                )
            }
        >
            {criado ? (
                <div className="flex flex-col gap-5">
                    <div className="flex flex-col gap-2 rounded-xl bg-secondary p-4">
                        <p className="text-sm font-semibold text-primary">{criado.membro.nome}</p>
                        <p className="text-sm text-tertiary">
                            {criado.membro.email} · {criado.membro.papelRotulo}
                        </p>
                    </div>

                    <div className="flex flex-col gap-2">
                        <p className="text-sm font-medium text-secondary">Link do convite</p>
                        <p className="rounded-lg border border-secondary bg-primary p-3 text-sm break-all text-tertiary">{criado.conviteUrl}</p>
                        <p className="text-xs text-quaternary">Expira em {new Date(criado.expiraEm).toLocaleDateString("pt-BR")}.</p>
                    </div>

                    <div className="flex flex-col gap-3 sm:flex-row">
                        <Button color="secondary" size="lg" className="min-h-11" iconLeading={Link01} onClick={copiarLink}>
                            Copiar
                        </Button>
                        {whats && (
                            <Button color="secondary" size="lg" className="min-h-11" iconLeading={MessageChatCircle} href={whats} target="_blank">
                                Enviar no WhatsApp
                            </Button>
                        )}
                    </div>
                </div>
            ) : (
                <form id="form-convite" onSubmit={enviar} noValidate className="flex flex-col gap-5">
                    <Input
                        label="Nome"
                        name="nome"
                        autoFocus
                        isRequired
                        size="md"
                        placeholder="Ex.: Maria Souza"
                        value={form.nome}
                        onChange={(nome) => setForm((f) => ({ ...f, nome }))}
                        isInvalid={!!fields.nome}
                        hint={fields.nome}
                    />
                    <Input
                        label="E-mail"
                        name="email"
                        type="email"
                        inputMode="email"
                        autoComplete="off"
                        isRequired
                        size="md"
                        placeholder="maria@oficina.com.br"
                        value={form.email}
                        onChange={(email) => setForm((f) => ({ ...f, email }))}
                        isInvalid={!!fields.email}
                        hint={fields.email ?? "É por aqui que a pessoa entra no sistema."}
                    />
                    <Input
                        label="WhatsApp (opcional)"
                        name="telefone"
                        type="tel"
                        inputMode="numeric"
                        size="md"
                        placeholder="(85) 99999-0000"
                        value={formatPhone(form.telefone)}
                        onChange={(telefone) => setForm((f) => ({ ...f, telefone: phoneDigits(telefone) }))}
                        isInvalid={!!fields.telefone}
                        hint={fields.telefone ?? "Para avisar sobre OS atribuídas a ela."}
                    />
                    <Select
                        label="Papel"
                        options={papeisAtribuiveis(role)}
                        value={form.papel}
                        onChange={(papel) => setForm((f) => ({ ...f, papel: papel as UserRole }))}
                        isRequired
                        hint={role === "Owner" ? undefined : "Só o dono da oficina pode convidar outro dono."}
                    />
                    {erro && (
                        <p role="alert" className="text-sm text-error-primary">
                            {erro}
                        </p>
                    )}
                </form>
            )}
        </Drawer>
    );
}
