// /login · Entrar (TELAS §3.1): e-mail, senha (mostrar/ocultar), "Entrar", "Esqueci a senha". Erro inline em pt-BR;
// `usuario_inativo` orienta a falar com o gerente. Enter envia. Com sessão válida, vai direto para o app.
import { type FormEvent, useState } from "react";
import { Link, Navigate, useLocation, useNavigate } from "react-router";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { AuthLayout } from "@/components/features/auth/auth-layout";
import { ApiError, errorMessage } from "@/lib/api";
import { useAuth } from "@/lib/auth";

function loginErrorMessage(error: unknown): string {
    if (error instanceof ApiError) {
        if (error.code === "credenciais_invalidas" || error.status === 401) return "E-mail ou senha incorretos.";
        if (error.code === "usuario_inativo") return "Seu usuário está desativado. Fale com o gerente da oficina.";
        if (error.status === 429) return "Muitas tentativas. Aguarde um minuto e tente de novo.";
    }
    return errorMessage(error, "Não deu para entrar agora. Tente de novo.");
}

export default function LoginPage() {
    const navigate = useNavigate();
    const location = useLocation();
    const { login, isAuthenticated, isLoading } = useAuth();
    const [email, setEmail] = useState("");
    const [senha, setSenha] = useState("");
    const [error, setError] = useState<string | null>(null);
    const [submitting, setSubmitting] = useState(false);

    const from = (location.state as { from?: string } | null)?.from;
    const destination = from && from !== "/login" ? from : "/";

    if (!isLoading && isAuthenticated) return <Navigate to={destination} replace />;

    async function handleSubmit(event: FormEvent) {
        event.preventDefault();
        if (!email.trim() || !senha) {
            setError("Informe e-mail e senha.");
            return;
        }
        setSubmitting(true);
        setError(null);
        try {
            await login(email, senha);
            navigate(destination, { replace: true });
        } catch (err) {
            setError(loginErrorMessage(err));
        } finally {
            setSubmitting(false);
        }
    }

    return (
        <AuthLayout
            title="Entrar"
            subtitle="Use o e-mail e a senha da sua conta na oficina."
            footer={
                <Link to="/recuperar-senha" className="min-h-11 content-center font-semibold text-brand-secondary hover:text-brand-secondary_hover">
                    Esqueci a senha
                </Link>
            }
        >
            <form onSubmit={handleSubmit} noValidate className="flex flex-col gap-5">
                <Input
                    label="E-mail"
                    type="email"
                    name="email"
                    autoComplete="email"
                    inputMode="email"
                    autoFocus
                    isRequired
                    size="md"
                    placeholder="voce@oficina.com.br"
                    value={email}
                    onChange={setEmail}
                    isInvalid={!!error}
                />
                <Input
                    label="Senha"
                    type="password"
                    name="password"
                    autoComplete="current-password"
                    isRequired
                    size="md"
                    placeholder="Sua senha"
                    value={senha}
                    onChange={setSenha}
                    isInvalid={!!error}
                    hint={error ?? undefined}
                />
                <Button type="submit" size="lg" className="min-h-12 w-full" isLoading={submitting} showTextWhileLoading>
                    Entrar
                </Button>
            </form>
        </AuthLayout>
    );
}
