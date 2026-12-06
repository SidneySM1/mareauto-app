// Medidor de força de senha (convite e redefinição). Regra mínima para aceitar: 8 caracteres e pontuação ≥ 2.
import { cx } from "@/utils/cx";

export const MIN_PASSWORD_LENGTH = 8;

/** 0–4: tamanho ≥ 8, maiúscula+minúscula, número, símbolo; ≥ 12 caracteres dá um ponto extra (teto 4). */
export function passwordScore(password: string): number {
    if (!password) return 0;
    let score = 0;
    if (password.length >= MIN_PASSWORD_LENGTH) score++;
    if (/[a-z]/.test(password) && /[A-Z]/.test(password)) score++;
    if (/\d/.test(password)) score++;
    if (/[^A-Za-z0-9]/.test(password)) score++;
    if (password.length >= 12) score++;
    return Math.min(score, 4);
}

export function isAcceptablePassword(password: string): boolean {
    return password.length >= MIN_PASSWORD_LENGTH && passwordScore(password) >= 2;
}

/** Mensagem de validação (ou null quando aceitável). */
export function passwordError(password: string): string | null {
    if (password.length < MIN_PASSWORD_LENGTH) return `Use pelo menos ${MIN_PASSWORD_LENGTH} caracteres.`;
    if (passwordScore(password) < 2) return "Misture letras maiúsculas e minúsculas, números ou símbolos.";
    return null;
}

const LABELS = ["Muito fraca", "Fraca", "Razoável", "Boa", "Forte"];
const COLORS = ["bg-error-solid", "bg-error-solid", "bg-warning-solid", "bg-success-solid", "bg-success-solid"];

export function PasswordStrength({ value, className }: { value: string; className?: string }) {
    const score = passwordScore(value);
    if (!value) return null;
    return (
        <div className={cx("flex flex-col gap-1.5", className)} aria-live="polite">
            <div className="flex gap-1" aria-hidden="true">
                {[1, 2, 3, 4].map((level) => (
                    <span key={level} className={cx("h-1.5 flex-1 rounded-full bg-quaternary transition-colors", level <= score && COLORS[score])} />
                ))}
            </div>
            <p className="text-xs text-tertiary">
                Força da senha: <span className="font-medium text-secondary">{LABELS[score]}</span>
            </p>
        </div>
    );
}
