// /convite/:token · Aceitar convite (TELAS §3.1): nome da oficina e papel, nome, senha (medidor), "Criar minha conta".
// Inválido/expirado: mensagem + "Peça um novo convite ao gerente". Aceitar já entra logado (API §1).
import { type FormEvent, useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { AuthLayout } from "@/components/features/auth/auth-layout";
import { PasswordStrength, passwordError } from "@/components/features/auth/password-strength";
import { ErrorState } from "@/components/shared/error-state";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { ApiError, api, errorMessage } from "@/lib/api";
import type { ConviteInfo } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { roleLabel } from "@/lib/labels";

export default function ConvitePage() {
    const { token = "" } = useParams();
    const navigate = useNavigate();
    const { loginWithTokens } = useAuth();
    const [info, setInfo] = useState<ConviteInfo | null>(null);
    const [loadError, setLoadError] = useState<unknown>(null);
    const [loading, setLoading] = useState(true);
    const [nome, setNome] = useState("");
    const [senha, setSenha] = useState("");
    const [confirmacao, setConfirmacao] = useState("");
    const [error, setError] = useState<string | null>(null);
    const [submitting, setSubmitting] = useState(false);

    useEffect(() => {
        let active = true;
        setLoading(true);
        api.auth
            .convite(token)
            .then((data) => {
                if (!active) return;
                setInfo(data);
                setNome(data.nome ?? "");
            })
            .catch((err) => active && setLoadError(err))
            .finally(() => active && setLoading(false));
        return () => {
            active = false;
        };
    }, [token]);

    async function handleSubmit(event: FormEvent) {
        event.preventDefault();
        if (!nome.trim()) return setError("Informe seu nome.");
        const pwError = passwordError(senha);
        if (pwError) return setError(pwError);
        if (senha !== confirmacao) return setError("As senhas não conferem.");
        setSubmitting(true);
        setError(null);
        try {
            const tokens = await api.auth.aceitarConvite(token, { nome: nome.trim(), senha });
            await loginWithTokens(tokens);
            navigate("/", { replace: true });
        } catch (err) {
            setError(errorMessage(err, "Não deu para criar a conta. Tente de novo."));
        } finally {
            setSubmitting(false);
        }
    }

    if (loading) {
        return (
            <AuthLayout title="Aceitar convite">
                <SkeletonList variant="line" count={3} />
            </AuthLayout>
        );
    }

    if (loadError || !info) {
        const apiError = loadError instanceof ApiError ? loadError : null;
        const expired = apiError?.code === "convite_expirado" || apiError?.status === 410;
        return (
            <AuthLayout title={expired ? "Convite expirado" : "Convite inválido"}>
                <ErrorState
                    compact
                    title={expired ? "Este convite venceu." : "Este link de convite não é válido."}
                    description="Peça um novo convite ao gerente da oficina. Ele pode reenviar pela tela Equipe."
                    error={apiError?.status === 404 || expired ? undefined : loadError}
                />
                <Button href="/login" color="secondary" size="lg" className="min-h-12 w-full">
                    Ir para entrar
                </Button>
            </AuthLayout>
        );
    }

    return (
        <AuthLayout
            title={`Bem-vindo à ${info.oficina}`}
            subtitle={
                <>
                    Você foi convidado como <span className="font-semibold text-secondary">{roleLabel(info.papel)}</span>. Defina sua senha para criar a conta.
                </>
            }
            footer={
                <Link to="/login" className="min-h-11 content-center font-semibold text-brand-secondary hover:text-brand-secondary_hover">
                    Já tenho conta
                </Link>
            }
        >
            <form onSubmit={handleSubmit} noValidate className="flex flex-col gap-5">
                <Input label="Seu nome" name="name" autoComplete="name" isRequired size="md" value={nome} onChange={setNome} autoFocus={!info.nome} />
                {info.email && <Input label="E-mail" type="email" size="md" value={info.email} isReadOnly isDisabled />}
                <div className="flex flex-col gap-2">
                    <Input
                        label="Senha"
                        type="password"
                        name="new-password"
                        autoComplete="new-password"
                        isRequired
                        size="md"
                        placeholder="Mínimo de 8 caracteres"
                        value={senha}
                        onChange={setSenha}
                        autoFocus={!!info.nome}
                    />
                    <PasswordStrength value={senha} />
                </div>
                <Input
                    label="Confirmar senha"
                    type="password"
                    name="confirm-password"
                    autoComplete="new-password"
                    isRequired
                    size="md"
                    value={confirmacao}
                    onChange={setConfirmacao}
                    isInvalid={!!error}
                    hint={error ?? undefined}
                />
                <Button type="submit" size="lg" className="min-h-12 w-full" isLoading={submitting} showTextWhileLoading>
                    Criar minha conta
                </Button>
            </form>
        </AuthLayout>
    );
}
