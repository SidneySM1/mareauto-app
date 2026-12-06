// /perfil · Perfil (TELAS §3.31) · todos os papéis.
// Dados pessoais (nome, telefone), foto (upload por POST /api/arquivos), tema e densidade
// (`preferencias` → AppUser.PreferencesJson; o tema também é aplicado na hora pelo ThemeProvider),
// aviso por WhatsApp e troca de senha. Cartões empilhados: funciona em 390 px sem rolagem lateral.
import { type FormEvent, type ReactNode, useEffect, useRef, useState } from "react";
import { Camera01, Lock01, Palette, User01 } from "@untitledui/icons";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Avatar } from "@/components/base/avatar/avatar";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { Toggle } from "@/components/base/toggle/toggle";
import { ErrorState } from "@/components/shared/error-state";
import { SkeletonCard } from "@/components/shared/skeleton-card";
import { ApiError, api, errorMessage } from "@/lib/api";
import type { Densidade, Perfil, TemaPreferido } from "@/lib/api/equipe";
import { equipeApi, equipeKeys } from "@/lib/api/equipe";
import { useAuth } from "@/lib/auth";
import { DENSIDADE_ITEMS, TEMA_ITEMS, ultimoAcessoLabel } from "@/lib/labels/equipe";
import { notify } from "@/lib/notify";
import { useTheme } from "@/providers/theme-provider";
import { formatPhone, isValidPhone, phoneDigits, toE164 } from "@/utils/phone";

/** Cartão com título e ícone — o mesmo molde nas três seções da página. */
function Cartao({ icone: Icone, titulo, descricao, children }: { icone: typeof User01; titulo: string; descricao: string; children: ReactNode }) {
    return (
        <section className="flex flex-col gap-5 rounded-xl bg-primary p-4 shadow-xs ring-1 ring-secondary lg:p-6">
            <div className="flex items-start gap-3">
                <Icone className="mt-0.5 size-5 shrink-0 text-fg-brand-primary" aria-hidden="true" />
                <div className="flex flex-col gap-0.5">
                    <h2 className="text-md font-semibold text-primary">{titulo}</h2>
                    <p className="text-sm text-tertiary">{descricao}</p>
                </div>
            </div>
            {children}
        </section>
    );
}

export default function PerfilPage() {
    const { tenant, user, refreshMe } = useAuth();
    const { theme, setTheme } = useTheme();
    const queryClient = useQueryClient();

    const perfil = useQuery({
        queryKey: equipeKeys.perfil(tenant?.id, user?.id),
        queryFn: () => equipeApi.perfil(),
    });

    const [form, setForm] = useState({ nome: "", telefone: "" });
    const [fields, setFields] = useState<Record<string, string>>({});
    const [notificar, setNotificar] = useState(true);
    const [densidade, setDensidade] = useState<Densidade>("confortavel");
    const arquivoRef = useRef<HTMLInputElement>(null);

    // Carrega o formulário quando a resposta chega (e quando ela é revalidada). O tema gravado no
    // servidor vale para qualquer aparelho: ao chegar, ele passa a valer sobre o localStorage.
    useEffect(() => {
        const p = perfil.data;
        if (!p) return;
        setForm({ nome: p.nome, telefone: p.telefone ?? "" });
        setNotificar(p.notificarPorWhatsApp);
        setDensidade(p.preferencias.densidade ?? "confortavel");
        if (p.preferencias.tema) setTheme(p.preferencias.tema);
    }, [perfil.data, setTheme]);

    function atualizarCache(novo: Perfil) {
        queryClient.setQueryData(equipeKeys.perfil(tenant?.id, user?.id), novo);
        queryClient.invalidateQueries({ queryKey: ["equipe", tenant?.id ?? null] });
        // O nome e a foto aparecem no AccountCard: o /me precisa ser relido.
        refreshMe();
    }

    const salvar = useMutation({
        mutationFn: () =>
            equipeApi.salvarPerfil({
                nome: form.nome.trim(),
                telefone: form.telefone ? toE164(form.telefone) : null,
                notificarPorWhatsApp: notificar,
                preferencias: { tema: theme as TemaPreferido, densidade },
            }),
        onSuccess: (novo) => {
            atualizarCache(novo);
            notify.success("Perfil salvo", "Seus dados já valem em todas as telas.");
        },
        onError: (error) => {
            if (error instanceof ApiError && error.fields) setFields(error.fields);
            notify.warning("Não deu para salvar o perfil", errorMessage(error));
        },
    });

    const trocarFoto = useMutation({
        mutationFn: async (arquivo: File) => {
            const enviado = await api.auth.upload(arquivo);
            return equipeApi.salvarPerfil({ avatarUrl: enviado.url });
        },
        onSuccess: (novo) => {
            atualizarCache(novo);
            notify.success("Foto atualizada");
        },
        onError: (error) => notify.warning("Não deu para enviar a foto", errorMessage(error)),
    });

    const [senha, setSenha] = useState({ atual: "", nova: "", confirmacao: "" });
    const [erroSenha, setErroSenha] = useState<Record<string, string>>({});

    const trocarSenha = useMutation({
        mutationFn: () => equipeApi.trocarSenha({ senhaAtual: senha.atual, novaSenha: senha.nova }),
        onSuccess: () => {
            setSenha({ atual: "", nova: "", confirmacao: "" });
            setErroSenha({});
            notify.success("Senha alterada", "As outras sessões foram encerradas por segurança.");
        },
        onError: (error) => {
            if (error instanceof ApiError && error.fields) setErroSenha(error.fields);
            else notify.warning("Não deu para trocar a senha", errorMessage(error));
        },
    });

    function salvarDados(event: FormEvent) {
        event.preventDefault();
        const novos: Record<string, string> = {};
        if (form.nome.trim().length < 2) novos.nome = "Informe seu nome.";
        if (form.telefone && !isValidPhone(form.telefone)) novos.telefone = "Telefone inválido. Use DDD + número.";
        setFields(novos);
        if (Object.keys(novos).length === 0) salvar.mutate();
    }

    function enviarSenha(event: FormEvent) {
        event.preventDefault();
        const novos: Record<string, string> = {};
        if (!senha.atual) novos.senhaAtual = "Informe a senha atual.";
        if (senha.nova.length < 8) novos.novaSenha = "A nova senha precisa ter pelo menos 8 caracteres.";
        else if (!/[a-zA-Z]/.test(senha.nova) || !/\d/.test(senha.nova)) novos.novaSenha = "Use letras e números na nova senha.";
        if (senha.nova !== senha.confirmacao) novos.confirmacao = "As senhas não são iguais.";
        setErroSenha(novos);
        if (Object.keys(novos).length === 0) trocarSenha.mutate();
    }

    if (perfil.isError) {
        return (
            <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
                <ErrorState error={perfil.error} onRetry={() => perfil.refetch()} isRetrying={perfil.isFetching} />
            </div>
        );
    }

    const p = perfil.data;

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-col gap-1">
                <h1 className="text-display-xs font-semibold text-primary">Perfil</h1>
                <p className="text-md text-tertiary">Seus dados, sua foto, o jeito que você vê o sistema e sua senha.</p>
            </header>

            {!p ? (
                <div className="flex flex-col gap-6">
                    <SkeletonCard lines={3} />
                    <SkeletonCard lines={2} />
                </div>
            ) : (
                <div className="flex max-w-3xl flex-col gap-6">
                    <Cartao icone={User01} titulo="Seus dados" descricao="O nome aparece nas OS, no orçamento e na agenda.">
                        <div className="flex flex-col gap-5">
                            <div className="flex flex-wrap items-center gap-4">
                                <Avatar size="xl" src={p.avatarUrl} alt={p.nome} initials={iniciais(p.nome)} />
                                <div className="flex flex-col gap-2">
                                    <div className="flex items-center gap-2">
                                        <span className="text-sm font-medium text-primary">{p.email}</span>
                                        <Badge size="sm" color="brand">
                                            {p.papelRotulo}
                                        </Badge>
                                    </div>
                                    <Button
                                        color="secondary"
                                        size="md"
                                        className="min-h-11 w-max"
                                        iconLeading={Camera01}
                                        isLoading={trocarFoto.isPending}
                                        showTextWhileLoading
                                        onClick={() => arquivoRef.current?.click()}
                                    >
                                        Trocar foto
                                    </Button>
                                    <input
                                        ref={arquivoRef}
                                        type="file"
                                        accept="image/*"
                                        className="hidden"
                                        onChange={(e) => {
                                            const arquivo = e.target.files?.[0];
                                            e.target.value = "";
                                            if (arquivo) trocarFoto.mutate(arquivo);
                                        }}
                                    />
                                </div>
                            </div>

                            <form onSubmit={salvarDados} noValidate className="flex flex-col gap-5">
                                <Input
                                    label="Nome"
                                    name="nome"
                                    isRequired
                                    size="md"
                                    value={form.nome}
                                    onChange={(nome) => setForm((f) => ({ ...f, nome }))}
                                    isInvalid={!!fields.nome}
                                    hint={fields.nome}
                                />
                                <Input
                                    label="WhatsApp"
                                    name="telefone"
                                    type="tel"
                                    inputMode="numeric"
                                    size="md"
                                    placeholder="(85) 99999-0000"
                                    value={formatPhone(form.telefone)}
                                    onChange={(valor) => setForm((f) => ({ ...f, telefone: phoneDigits(valor) }))}
                                    isInvalid={!!fields.telefone}
                                    hint={fields.telefone ?? "Usado para avisar você sobre OS e lembretes."}
                                />
                                <Toggle
                                    label="Receber avisos por WhatsApp"
                                    hint="Desligado, você só recebe o sino dentro do sistema."
                                    isSelected={notificar}
                                    onChange={setNotificar}
                                    size="md"
                                    switchFirst
                                />
                                {p.especialidades.length > 0 && (
                                    <p className="text-sm text-tertiary">
                                        Especialidades: {p.especialidades.join(" · ")} · quem muda isso é o gerente, em Equipe.
                                    </p>
                                )}
                                <div className="flex items-center justify-between gap-3">
                                    <p className="text-xs text-quaternary">Último acesso: {ultimoAcessoLabel(p.ultimoAcesso)}</p>
                                    <Button type="submit" size="lg" className="min-h-11" isLoading={salvar.isPending} showTextWhileLoading>
                                        Salvar
                                    </Button>
                                </div>
                            </form>
                        </div>
                    </Cartao>

                    <Cartao icone={Palette} titulo="Aparência" descricao="Vale só para você, neste aparelho e nos próximos acessos.">
                        <div className="grid gap-5 sm:grid-cols-2">
                            <Select
                                label="Tema"
                                options={TEMA_ITEMS}
                                value={theme}
                                onChange={(valor) => {
                                    // Aplica na hora (ThemeProvider) e grava junto no "Salvar aparência".
                                    setTheme(valor as TemaPreferido);
                                }}
                            />
                            <Select label="Densidade" options={DENSIDADE_ITEMS} value={densidade} onChange={(valor) => setDensidade(valor as Densidade)} />
                        </div>
                        <Button
                            color="secondary"
                            size="lg"
                            className="min-h-11 w-max"
                            isLoading={salvar.isPending}
                            showTextWhileLoading
                            onClick={() => salvar.mutate()}
                        >
                            Salvar aparência
                        </Button>
                    </Cartao>

                    <Cartao icone={Lock01} titulo="Senha" descricao="Trocar a senha encerra as sessões abertas nos outros aparelhos.">
                        <form onSubmit={enviarSenha} noValidate className="flex flex-col gap-5">
                            <Input
                                label="Senha atual"
                                name="senhaAtual"
                                type="password"
                                autoComplete="current-password"
                                isRequired
                                size="md"
                                value={senha.atual}
                                onChange={(atual) => setSenha((s) => ({ ...s, atual }))}
                                isInvalid={!!erroSenha.senhaAtual}
                                hint={erroSenha.senhaAtual}
                            />
                            <Input
                                label="Nova senha"
                                name="novaSenha"
                                type="password"
                                autoComplete="new-password"
                                isRequired
                                size="md"
                                value={senha.nova}
                                onChange={(nova) => setSenha((s) => ({ ...s, nova }))}
                                isInvalid={!!erroSenha.novaSenha}
                                hint={erroSenha.novaSenha ?? "Pelo menos 8 caracteres, com letras e números."}
                            />
                            <Input
                                label="Repita a nova senha"
                                name="confirmacao"
                                type="password"
                                autoComplete="new-password"
                                isRequired
                                size="md"
                                value={senha.confirmacao}
                                onChange={(confirmacao) => setSenha((s) => ({ ...s, confirmacao }))}
                                isInvalid={!!erroSenha.confirmacao}
                                hint={erroSenha.confirmacao}
                            />
                            <Button type="submit" size="lg" className="min-h-11 w-max" isLoading={trocarSenha.isPending} showTextWhileLoading>
                                Trocar senha
                            </Button>
                        </form>
                    </Cartao>
                </div>
            )}
        </div>
    );
}

function iniciais(nome: string) {
    const partes = nome.trim().split(/\s+/);
    const primeira = partes[0]?.[0] ?? "";
    const ultima = partes.length > 1 ? (partes[partes.length - 1][0] ?? "") : "";
    return (primeira + ultima).toUpperCase();
}
