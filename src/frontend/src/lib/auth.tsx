// Sessão do app: guarda os tokens (lib/auth/session.ts), carrega o usuário via GET /api/auth/me e expõe
// `can(chave)` (matriz de permissions.ts com as flags do tenant) e `hasRole(...)`. Qualquer 401 sem renovação
// possível (evento "mare-unauthorized" do client.ts) encerra a sessão.
import { type ReactNode, createContext, useCallback, useContext, useEffect, useMemo, useRef, useState } from "react";
import { UNAUTHORIZED_EVENT, api } from "@/lib/api";
import type { LoginResponse, MeResponse, MeUsuario, ModulosFlags, TenantResumo, UserRole } from "@/lib/api/types";
import { DEFAULT_MODULOS } from "@/lib/api/types";
import { session } from "@/lib/auth/session";
import {
    DEFAULT_PERMISSION_FLAGS,
    type PermissionContext,
    type PermissionFlags,
    type PermissionInput,
    can as canByMatrix,
    flagsFromParametros,
} from "@/lib/permissions";
import { queryClient } from "@/lib/query";

/** Settings resumidas que já vêm no /me (as completas estão no useSettings). */
export interface MeSettings {
    modulos: ModulosFlags;
}

export interface AuthContextType {
    user: MeUsuario | null;
    tenant: TenantResumo | null;
    settings: MeSettings;
    /** Permissões efetivas devolvidas pelo backend (informativo; a decisão de UI é a matriz). */
    permissoes: string[];
    role: UserRole | null;
    isAuthenticated: boolean;
    /** true enquanto há token e o /me ainda não respondeu. */
    isLoading: boolean;
    /** E-mail + senha → tokens → /me. Erros chegam como ApiError (credenciais_invalidas, usuario_inativo…). */
    login: (email: string, senha: string) => Promise<void>;
    /** Abre a sessão com um par de tokens já emitido (aceite de convite). */
    loginWithTokens: (tokens: LoginResponse) => Promise<void>;
    logout: () => void;
    /** Busca o /me de novo (nome, papel, flags). Reaproveita uma resposta de menos de 5 s. */
    refreshMe: () => Promise<void>;
    hasRole: (...roles: UserRole[]) => boolean;
    /** Matriz de REQUISITOS §3 com as flags do tenant (`ctx` sobrescreve `isOwnRecord`/`needsWrite`/`flags`). */
    can: (chave: PermissionInput, ctx?: PermissionContext) => boolean;
    canAny: (chaves: readonly PermissionInput[], ctx?: PermissionContext) => boolean;
    /** Flags de TenantSettings usadas no modo `f`; o SettingsProvider atualiza quando GET /api/configuracoes responde. */
    permissionFlags: PermissionFlags;
    setPermissionFlags: (flags: Partial<PermissionFlags>) => void;
}

const AuthContext = createContext<AuthContextType | undefined>(undefined);

export const useAuth = (): AuthContextType => {
    const context = useContext(AuthContext);
    if (!context) throw new Error("useAuth precisa estar dentro de um AuthProvider");
    return context;
};

const FRESH_MS = 5_000;

export function AuthProvider({ children }: { children: ReactNode }) {
    const [me, setMe] = useState<MeResponse | null>(null);
    const [isLoading, setIsLoading] = useState(() => session.hasSession());
    const [permissionFlags, setFlags] = useState<PermissionFlags>(DEFAULT_PERMISSION_FLAGS);

    // Fim da sessão sem avisar a API: token vencido/revogado ou /me que falhou
    const endSession = useCallback(() => {
        session.clear();
        // Outro usuário não pode ver dados do anterior
        queryClient.clear();
        setMe(null);
        setFlags(DEFAULT_PERMISSION_FLAGS);
        setIsLoading(false);
    }, []);

    // Chamadas simultâneas ao /me compartilham a mesma requisição.
    const inFlight = useRef<Promise<void> | null>(null);
    const loadedAt = useRef(0);

    const loadMe = useCallback(() => {
        inFlight.current ??= api.auth
            .me()
            .then((data) => {
                loadedAt.current = Date.now();
                setMe(data);
                if (data.parametros) setFlags((prev) => ({ ...prev, ...flagsFromParametros(data.parametros) }));
            })
            .catch(endSession)
            .finally(() => {
                inFlight.current = null;
                setIsLoading(false);
            });
        return inFlight.current;
    }, [endSession]);

    useEffect(() => {
        if (session.hasSession()) loadMe();
    }, [loadMe]);

    useEffect(() => {
        window.addEventListener(UNAUTHORIZED_EVENT, endSession);
        return () => window.removeEventListener(UNAUTHORIZED_EVENT, endSession);
    }, [endSession]);

    const refreshMe = useCallback(() => (Date.now() - loadedAt.current < FRESH_MS ? Promise.resolve() : loadMe()), [loadMe]);

    const loginWithTokens = useCallback(
        async (tokens: LoginResponse) => {
            session.setTokens(tokens.accessToken, tokens.refreshToken);
            setIsLoading(true);
            await loadMe();
        },
        [loadMe],
    );

    const login = useCallback(
        async (email: string, senha: string) => {
            const tokens = await api.auth.login(email.trim(), senha);
            await loginWithTokens(tokens);
        },
        [loginWithTokens],
    );

    // Sair pelo botão: a API revoga o refresh. O token é lido na chamada, antes de a sessão ser limpa;
    // não espera a resposta nem trava a saída se a API falhar
    const logout = useCallback(() => {
        api.auth.logout(session.getRefreshToken()).catch(() => {});
        endSession();
    }, [endSession]);

    const role = me?.usuario.papel ?? null;

    const hasRole = useCallback((...roles: UserRole[]) => !!role && roles.includes(role), [role]);

    const can = useCallback(
        (chave: PermissionInput, ctx?: PermissionContext) => canByMatrix(role, chave, { ...ctx, flags: { ...permissionFlags, ...ctx?.flags } }),
        [role, permissionFlags],
    );

    const canAny = useCallback((chaves: readonly PermissionInput[], ctx?: PermissionContext) => chaves.some((chave) => can(chave, ctx)), [can]);

    const setPermissionFlags = useCallback((flags: Partial<PermissionFlags>) => setFlags((prev) => ({ ...prev, ...flags })), []);

    const value = useMemo<AuthContextType>(
        () => ({
            user: me?.usuario ?? null,
            tenant: me?.tenant ?? null,
            settings: { modulos: me?.modulos ?? DEFAULT_MODULOS },
            permissoes: me?.permissoes ?? [],
            role,
            isAuthenticated: !!me,
            isLoading,
            login,
            loginWithTokens,
            logout,
            refreshMe,
            hasRole,
            can,
            canAny,
            permissionFlags,
            setPermissionFlags,
        }),
        [me, role, isLoading, login, loginWithTokens, logout, refreshMe, hasRole, can, canAny, permissionFlags, setPermissionFlags],
    );

    return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}
