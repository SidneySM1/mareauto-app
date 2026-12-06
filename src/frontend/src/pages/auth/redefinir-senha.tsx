// /redefinir-senha/:token (TELAS §3.1): nova senha com medidor; link inválido/expirado oferece pedir outro.
import { type FormEvent, useState } from "react";
import { Link, useNavigate, useParams } from "react-router";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { AuthLayout } from "@/components/features/auth/auth-layout";
import { PasswordStrength, passwordError } from "@/components/features/auth/password-strength";
import { ApiError, api, errorMessage } from "@/lib/api";
import { notify } from "@/lib/notify";

export default function RedefinirSenhaPage() {
    const { token = "" } = useParams();
    const navigate = useNavigate();
    const [senha, setSenha] = useState("");
    const [confirmacao, setConfirmacao] = useState("");
    const [error, setError] = useState<string | null>(null);
    const [linkInvalid, setLinkInvalid] = useState(false);
    const [submitting, setSubmitting] = useState(false);

    async function handleSubmit(event: FormEvent) {
        event.preventDefault();
        const pwError = passwordError(senha);
        if (pwError) return setError(pwError);
        if (senha !== confirmacao) return setError("As senhas não conferem.");
        setSubmitting(true);
        setError(null);
        try {
            await api.auth.redefinirSenha(token, senha);
            notify.success("Senha redefinida", "Entre com a senha nova.");
            navigate("/login", { replace: true });
        } catch (err) {
            if (err instanceof ApiError && (err.status === 404 || err.status === 410 || err.status === 400)) setLinkInvalid(true);
            else setError(errorMessage(err, "Não deu para redefinir agora. Tente de novo."));
        } finally {
            setSubmitting(false);
        }
    }

    if (linkInvalid) {
        return (
            <AuthLayout title="Link inválido ou expirado" subtitle="O link para redefinir a senha vale por 1 hora e só pode ser usado uma vez.">
                <div className="flex flex-col gap-3">
                    <Button href="/recuperar-senha" size="lg" className="min-h-12 w-full">
                        Pedir um novo link
                    </Button>
                    <Button href="/login" color="secondary" size="lg" className="min-h-12 w-full">
                        Voltar para entrar
                    </Button>
                </div>
            </AuthLayout>
        );
    }

    return (
        <AuthLayout
            title="Nova senha"
            subtitle="Escolha uma senha com pelo menos 8 caracteres."
            footer={
                <Link to="/login" className="min-h-11 content-center font-semibold text-brand-secondary hover:text-brand-secondary_hover">
                    Voltar para entrar
                </Link>
            }
        >
            <form onSubmit={handleSubmit} noValidate className="flex flex-col gap-5">
                <div className="flex flex-col gap-2">
                    <Input
                        label="Nova senha"
                        type="password"
                        name="new-password"
                        autoComplete="new-password"
                        autoFocus
                        isRequired
                        size="md"
                        value={senha}
                        onChange={setSenha}
                    />
                    <PasswordStrength value={senha} />
                </div>
                <Input
                    label="Confirmar nova senha"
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
                    Salvar nova senha
                </Button>
            </form>
        </AuthLayout>
    );
}
