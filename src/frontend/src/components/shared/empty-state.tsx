// Estado vazio padrão (TELAS §0): ilustração SVG com tokens, título, uma linha, botão primário e link secundário.
// `NoResults` é a variante "Nada encontrado com estes filtros · Limpar filtros".
import type { FC, ReactNode } from "react";
import { isValidElement } from "react";
import { SearchRefraction } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { FeaturedIcon } from "@/components/foundations/featured-icon/featured-icon";
import { cx } from "@/utils/cx";

export interface EmptyStateAction {
    label: string;
    onClick?: () => void;
    href?: string;
    icon?: FC<{ className?: string }>;
}

export interface EmptyStateProps {
    title: string;
    description?: string;
    /** Botão primário: objeto `{ label, onClick|href, icon? }` ou um elemento pronto. */
    action?: EmptyStateAction | ReactNode;
    /** Link secundário (color="link-color"). */
    secondary?: EmptyStateAction | ReactNode;
    /** Ilustração própria; `false` esconde; sem informar usa a padrão (ou o `icon`). */
    illustration?: ReactNode | false;
    /** Ícone da Untitled UI no lugar da ilustração. */
    icon?: FC<{ className?: string }>;
    /** Versão menor para dentro de cards/abas. */
    compact?: boolean;
    className?: string;
    children?: ReactNode;
}

function isAction(value: unknown): value is EmptyStateAction {
    return !!value && typeof value === "object" && !isValidElement(value) && "label" in (value as object);
}

/** Ilustração padrão: cartões empilhados, só com tokens (currentColor = fg-quaternary; destaque brand). */
export function EmptyIllustration({ className }: { className?: string }) {
    return (
        <svg viewBox="0 0 160 120" fill="none" aria-hidden="true" className={cx("h-28 w-auto text-fg-quaternary", className)}>
            <rect x="26" y="34" width="108" height="64" rx="10" className="fill-secondary stroke-current" strokeWidth="1.5" />
            <rect x="36" y="24" width="88" height="64" rx="10" className="fill-primary stroke-current" strokeWidth="1.5" />
            <rect x="48" y="40" width="40" height="7" rx="3.5" className="fill-current opacity-40" />
            <rect x="48" y="54" width="64" height="6" rx="3" className="fill-current opacity-25" />
            <rect x="48" y="66" width="52" height="6" rx="3" className="fill-current opacity-25" />
            <circle cx="118" cy="30" r="14" className="fill-brand-solid" />
            <path d="M112 30.5l4 4 8-9" stroke="white" strokeWidth="2.5" strokeLinecap="round" strokeLinejoin="round" />
            <path d="M14 104c12-10 24-10 36 0s24 10 36 0 24-10 36 0 24 10 28 0" className="stroke-current opacity-30" strokeWidth="2" strokeLinecap="round" />
        </svg>
    );
}

function renderAction(action: EmptyStateAction | ReactNode, primary: boolean) {
    if (!action) return null;
    if (!isAction(action)) return action;
    const common = { size: primary ? ("lg" as const) : ("md" as const), iconLeading: action.icon, className: primary ? "min-h-11" : undefined };
    if (action.href) {
        return (
            <Button href={action.href} color={primary ? "primary" : "link-color"} {...common}>
                {action.label}
            </Button>
        );
    }
    return (
        <Button onClick={action.onClick} color={primary ? "primary" : "link-color"} {...common}>
            {action.label}
        </Button>
    );
}

export function EmptyState({ title, description, action, secondary, illustration, icon: Icon, compact, className, children }: EmptyStateProps) {
    const art =
        illustration === false ? null : illustration !== undefined ? (
            illustration
        ) : Icon ? (
            <FeaturedIcon icon={Icon} theme="modern" color="gray" size="lg" />
        ) : (
            <EmptyIllustration className={compact ? "h-20" : undefined} />
        );

    return (
        <div className={cx("flex flex-col items-center justify-center text-center", compact ? "gap-3 px-4 py-8" : "gap-4 px-4 py-12", className)} role="status">
            {art}
            <div className="flex max-w-md flex-col gap-1">
                <h2 className={cx("font-semibold text-primary", compact ? "text-md" : "text-lg")}>{title}</h2>
                {description && <p className="text-sm text-tertiary">{description}</p>}
            </div>
            {children}
            {(action || secondary) && (
                <div className="mt-1 flex flex-col items-center gap-3 sm:flex-row">
                    {renderAction(action, true)}
                    {renderAction(secondary, false)}
                </div>
            )}
        </div>
    );
}

interface NoResultsProps {
    onClear?: () => void;
    title?: string;
    description?: string;
    className?: string;
}

/** "Nada encontrado com estes filtros · Limpar filtros" (TELAS §0). */
export function NoResults({ onClear, title = "Nada encontrado com estes filtros", description, className }: NoResultsProps) {
    return (
        <EmptyState
            compact
            icon={SearchRefraction}
            title={title}
            description={description}
            secondary={onClear ? { label: "Limpar filtros", onClick: onClear } : undefined}
            className={className}
        />
    );
}
