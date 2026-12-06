// Estado de erro padrão (TELAS §0): "Não deu para carregar. Tentar de novo". Mostra a mensagem da API quando houver.
import { AlertCircle } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { FeaturedIcon } from "@/components/foundations/featured-icon/featured-icon";
import { ApiError, errorMessage } from "@/lib/api";
import { cx } from "@/utils/cx";

export interface ErrorStateProps {
    title?: string;
    /** Texto explicativo; sem informar usa a mensagem do `error` (se for ApiError) ou um padrão. */
    description?: string;
    error?: unknown;
    onRetry?: () => void;
    retryLabel?: string;
    isRetrying?: boolean;
    compact?: boolean;
    className?: string;
}

export function ErrorState({
    title = "Não deu para carregar.",
    description,
    error,
    onRetry,
    retryLabel = "Tentar de novo",
    isRetrying,
    compact,
    className,
}: ErrorStateProps) {
    // 403 modulo_desligado / sem_permissao têm texto próprio e não adianta tentar de novo
    const apiError = error instanceof ApiError ? error : null;
    const text = description ?? (error ? errorMessage(error, "Confira sua conexão e tente de novo.") : "Confira sua conexão e tente de novo.");
    const canRetry = onRetry && apiError?.status !== 403;

    return (
        <div role="alert" className={cx("flex flex-col items-center justify-center text-center", compact ? "gap-3 px-4 py-8" : "gap-4 px-4 py-12", className)}>
            <FeaturedIcon icon={AlertCircle} theme="modern" color="error" size={compact ? "md" : "lg"} />
            <div className="flex max-w-md flex-col gap-1">
                <h2 className={cx("font-semibold text-primary", compact ? "text-md" : "text-lg")}>{title}</h2>
                <p className="text-sm text-tertiary">{text}</p>
                {apiError?.code && <p className="text-xs text-quaternary">código: {apiError.code}</p>}
            </div>
            {canRetry && (
                <Button color="secondary" size={compact ? "md" : "lg"} onClick={onRetry} isLoading={isRetrying} showTextWhileLoading className="min-h-11">
                    {retryLabel}
                </Button>
            )}
        </div>
    );
}
