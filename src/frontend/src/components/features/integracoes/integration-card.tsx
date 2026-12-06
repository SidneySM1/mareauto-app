// Card de uma integração na grade de /integracoes (TELAS §3.28): selo de estado com ponto de cor,
// última verificação, dica, botões Configurar e Testar, e o conteúdo específico do provedor como
// `children`. Cards "em breve" ficam com o toggle travado e explicam por quê.
import type { ReactNode } from "react";
import { Clock, Lock01, PlayCircle, Settings01 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { Toggle } from "@/components/base/toggle/toggle";
import type { IntegracaoResumo } from "@/lib/api/integracoes";
import type { IntegrationStatus } from "@/lib/api/types";
import { AVISO_EM_BREVE, INTEGRATION_STATUS_COLORS, integrationStatusLabel } from "@/lib/labels/integracoes";
import { cx } from "@/utils/cx";

const PONTO: Record<"gray" | "success" | "error", string> = {
    gray: "bg-fg-quaternary",
    success: "bg-success-solid",
    error: "bg-error-solid",
};

/** Selo "Funcionando / Com erro / Não configurada" com ponto de cor + texto (nunca só cor). */
export function IntegrationStatusBadge({ status, className }: { status: IntegrationStatus; className?: string }) {
    const cor = INTEGRATION_STATUS_COLORS[status] ?? "gray";
    return (
        <span
            className={cx(
                "inline-flex items-center gap-1.5 rounded-full bg-secondary px-2.5 py-1 text-xs font-medium text-secondary ring-1 ring-secondary ring-inset",
                className,
            )}
        >
            <span aria-hidden="true" className={cx("size-2 shrink-0 rounded-full", PONTO[cor])} />
            {integrationStatusLabel(status)}
        </span>
    );
}

/** "Verificado há 3 min" — sem biblioteca de datas, que não entra só por isto. */
export function verificadoEm(iso: string | null | undefined): string | null {
    if (!iso) return null;
    const quando = new Date(iso).getTime();
    if (Number.isNaN(quando)) return null;

    const minutos = Math.max(0, Math.round((Date.now() - quando) / 60_000));
    if (minutos < 1) return "Verificado agora";
    if (minutos < 60) return `Verificado há ${minutos} min`;

    const horas = Math.round(minutos / 60);
    if (horas < 24) return `Verificado há ${horas} h`;

    const dias = Math.round(horas / 24);
    return dias === 1 ? "Verificado ontem" : `Verificado há ${dias} dias`;
}

export interface IntegrationCardProps {
    resumo: IntegracaoResumo;
    /** Ícone do card (Untitled UI). */
    icon?: React.FC<{ className?: string }>;
    /** Resumo próprio do provedor (sessão, modelo, cache…), acima dos botões. */
    children?: ReactNode;
    /** Abre o slideout de configuração; ausente esconde o botão. */
    onConfigurar?: () => void;
    onTestar?: () => void;
    isTesting?: boolean;
    /** Liga/desliga pelo próprio card; ausente esconde o toggle. */
    onToggle?: (ligado: boolean) => void;
    isToggling?: boolean;
    podeEditar?: boolean;
    podeTestar?: boolean;
    className?: string;
}

export function IntegrationCard({
    resumo,
    icon: Icon,
    children,
    onConfigurar,
    onTestar,
    isTesting,
    onToggle,
    isToggling,
    podeEditar = true,
    podeTestar = true,
    className,
}: IntegrationCardProps) {
    const emBreve = resumo.disponivel === "em_breve";

    return (
        <section
            className={cx(
                "flex flex-col gap-4 rounded-xl bg-primary p-4 ring-1 ring-secondary ring-inset sm:p-5",
                emBreve && "opacity-90",
                className,
            )}
            aria-labelledby={`integracao-${resumo.provider}`}
        >
            <header className="flex items-start gap-3">
                {Icon && (
                    <span aria-hidden="true" className="flex size-10 shrink-0 items-center justify-center rounded-lg bg-brand-primary">
                        <Icon className="size-5 text-featured-icon-light-fg-brand" />
                    </span>
                )}
                <div className="flex min-w-0 flex-1 flex-col gap-1">
                    <h2 id={`integracao-${resumo.provider}`} className="text-md font-semibold text-primary">
                        {resumo.rotulo}
                    </h2>
                    <p className="text-sm text-tertiary">{resumo.hint}</p>
                </div>
                {onToggle && (
                    <Toggle
                        size="sm"
                        aria-label={`Ligar ${resumo.rotulo}`}
                        isSelected={resumo.enabled}
                        isDisabled={emBreve || !podeEditar || isToggling}
                        onChange={onToggle}
                    />
                )}
            </header>

            <div className="flex flex-wrap items-center gap-2">
                {emBreve ? (
                    <span className="inline-flex items-center gap-1.5 rounded-full bg-secondary px-2.5 py-1 text-xs font-medium text-secondary ring-1 ring-secondary ring-inset">
                        <Lock01 aria-hidden="true" className="size-3 text-fg-quaternary" />
                        Em breve
                    </span>
                ) : (
                    <IntegrationStatusBadge status={resumo.status} />
                )}
                {!emBreve && verificadoEm(resumo.lastCheckedAt) && (
                    <span className="inline-flex items-center gap-1 text-xs text-quaternary">
                        <Clock aria-hidden="true" className="size-3" />
                        {verificadoEm(resumo.lastCheckedAt)}
                    </span>
                )}
            </div>

            {resumo.statusDetail && !emBreve && (
                <p
                    className={cx(
                        "rounded-lg px-3 py-2 text-sm",
                        resumo.status === "Error" ? "bg-error-primary text-error-primary" : "bg-secondary text-secondary",
                    )}
                >
                    {resumo.statusDetail}
                </p>
            )}

            {children && <div className="flex flex-col gap-3">{children}</div>}

            <footer className="mt-auto flex flex-wrap gap-2 pt-1">
                {emBreve ? (
                    <p className="text-xs text-quaternary">{AVISO_EM_BREVE}</p>
                ) : (
                    <>
                        {onConfigurar && (
                            <Button
                                size="sm"
                                color="secondary"
                                iconLeading={Settings01}
                                onClick={onConfigurar}
                                isDisabled={!podeEditar}
                                className="min-h-11"
                            >
                                Configurar
                            </Button>
                        )}
                        {onTestar && (
                            <Button
                                size="sm"
                                color="tertiary"
                                iconLeading={PlayCircle}
                                onClick={onTestar}
                                isLoading={isTesting}
                                isDisabled={!podeTestar || !resumo.enabled}
                                className="min-h-11"
                            >
                                Testar
                            </Button>
                        )}
                    </>
                )}
            </footer>
        </section>
    );
}
