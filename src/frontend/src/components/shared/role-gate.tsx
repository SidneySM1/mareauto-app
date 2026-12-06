// Guarda de acesso por permissão (permissions.ts), flag de módulo (useSettings) e/ou papel. Em rotas, redireciona
// para /sem-acesso (nunca tela branca — TELAS §0); inline (`mode="hide"`), só esconde ou mostra o `fallback`.
import type { ReactNode } from "react";
import { Navigate, useLocation } from "react-router";
import type { UserRole } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import type { PermissionInput } from "@/lib/permissions";
import { type ModuleKey, useSettings } from "@/lib/settings";

export interface AccessRule {
    /** Uma chave ou várias (basta uma). */
    permission?: PermissionInput | readonly PermissionInput[];
    /** Módulo opcional que precisa estar ligado. */
    module?: ModuleKey;
    /** Papéis aceitos (além da permissão, quando as duas forem informadas). */
    roles?: readonly UserRole[];
    /** Para permissões em modo `p`. */
    isOwnRecord?: boolean;
}

export type AccessDenialReason = "permission" | "module" | "role" | null;

export interface AccessResult {
    allowed: boolean;
    reason: AccessDenialReason;
}

/** Avalia a regra com o usuário logado. Sem regra alguma → permitido. */
export function useAccess(rule: AccessRule): AccessResult {
    const { role, can } = useAuth();
    const { isModuleEnabled } = useSettings();

    if (rule.module && !isModuleEnabled(rule.module)) return { allowed: false, reason: "module" };
    if (rule.roles && (!role || !rule.roles.includes(role))) return { allowed: false, reason: "role" };
    if (rule.permission) {
        const keys = Array.isArray(rule.permission) ? rule.permission : [rule.permission as PermissionInput];
        if (!keys.some((key) => can(key, { isOwnRecord: rule.isOwnRecord }))) return { allowed: false, reason: "permission" };
    }
    return { allowed: true, reason: null };
}

interface RoleGateProps extends AccessRule {
    /** "redirect" (padrão, para rotas) manda a /sem-acesso; "hide" não renderiza (ou renderiza `fallback`). */
    mode?: "redirect" | "hide";
    fallback?: ReactNode;
    children: ReactNode;
}

export function RoleGate({ mode = "redirect", fallback = null, children, ...rule }: RoleGateProps) {
    const { allowed, reason } = useAccess(rule);
    const location = useLocation();

    if (allowed) return <>{children}</>;
    if (mode === "hide") return <>{fallback}</>;
    return <Navigate to="/sem-acesso" replace state={{ from: location.pathname, reason, module: rule.module ?? null }} />;
}

/** Atalho para mostrar/esconder um botão: `<Can permission="os.criar"><Button/></Can>`. */
export function Can({ children, fallback, ...rule }: Omit<RoleGateProps, "mode">) {
    return (
        <RoleGate mode="hide" fallback={fallback} {...rule}>
            {children}
        </RoleGate>
    );
}
