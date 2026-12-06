// /recuperar-senha (TELAS §3.1): e-mail → confirmação neutra (a API sempre responde 204, não revela se existe).
import { type FormEvent, useState } from "react";
import { Mail01 } from "@untitledui/icons";
import { Link } from "react-router";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { AuthLayout } from "@/components/features/auth/auth-layout";
import { FeaturedIcon } from "@/components/foundations/featured-icon/featured-icon";
import { ApiError, api, errorMessage } from "@/lib/api";

export default function RecuperarSenhaPage() {
    const [email, setEmail] = useState("");
    const [sentTo, setSentTo] = useState<string | null>(null);
    const [error, setError] = useState<string | null>(null);
    const [submitting, setSubmitting] = useState(false);

    async function handleSubmit(event: FormEvent) {
        event.preventDefault();
        if (!email.trim()) return setError("Informe seu e-mail.");
        setSubmitting(true);
        setError(null);
        try {
            await api.auth.recuperarSenha(email.trim());
            setSentTo(email.trim());
        } catch (err) {
            setError(
                err instanceof ApiError && err.status === 429
                    ? "Muitas tentativas. Aguarde um minuto e tente de novo."
                    : errorMessage(err, "Não deu para enviar agora. Tente de novo."),
            );
        } finally {
            setSubmitting(false);
        }
    }

    const backLink = (
        <Link to="/login" className="min-h-11 content-center font-semibold text-brand-secondary hover:text-brand-secondary_hover">
            Voltar para entrar
        </Link>
    );

    if (sentTo) {
        return (
            <AuthLayout title="Verifique seu e-mail" footer={backLink}>
                <div className="flex flex-col gap-4">
                    <FeaturedIcon icon={Mail01} theme="modern" color="brand" size="lg" />
                    <p className="text-md text-tertiary">
                        Se existir uma conta com <span className="font-medium text-secondary">{sentTo}</span>, enviamos um link para redefinir a senha. Ele vale
                        por 1 hora.
                    </p>
                    <p className="text-sm text-tertiary">Sem e-mail configurado na oficina, o gerente consegue gerar o link pela tela Equipe.</p>
                    <Button color="secondary" size="lg" className="min-h-12 w-full" onClick={() => setSentTo(null)}>
                        Usar outro e-mail
                    </Button>
                </div>
            </AuthLayout>
        );
    }

    return (
        <AuthLayout title="Recuperar senha" subtitle="Informe o e-mail da sua conta e enviamos um link para criar uma senha nova." footer={backLink}>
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
                    value={email}
                    onChange={setEmail}
                    isInvalid={!!error}
                    hint={error ?? undefined}
                />
                <Button type="submit" size="lg" className="min-h-12 w-full" isLoading={submitting} showTextWhileLoading>
                    Enviar link
                </Button>
            </form>
        </AuthLayout>
    );
}
