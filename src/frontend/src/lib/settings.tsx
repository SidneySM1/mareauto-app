// Configurações do tenant para o front (FUN-04): flags de módulo (vêm no /me, disponíveis na hora) +
// parâmetros/termos/chips de GET /api/configuracoes (uma chamada, cache do TanStack Query). O front lê uma vez
// e esconde menus, campos e colunas. Enquanto a chamada não responde, valem os padrões de DOMINIO §2.2.
import { type ReactNode, createContext, useCallback, useContext, useEffect, useMemo } from "react";
import { useQuery } from "@tanstack/react-query";
import { api } from "@/lib/api";
import type { ConfiguracoesResponse, ModulosFlags, OficinaConfig, TenantParametros, TermosConfig } from "@/lib/api/types";
import { DEFAULT_MODULOS, DEFAULT_PARAMETROS } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { type PermissionFlags, flagsFromParametros } from "@/lib/permissions";

/** Chaves dos módulos opcionais (REQUISITOS §1) como aparecem em `modulos` do /me e de /configuracoes. */
export type ModuleKey = keyof ModulosFlags;

/** Flag correspondente em `TenantSettings` (só para documentação/mensagens). */
export const MODULE_FLAG_NAMES: Record<ModuleKey, string> = {
    estoque: "StockEnabled",
    financeiro: "FinanceEnabled",
    comissao: "CommissionEnabled",
    pesquisa: "SurveyEnabled",
    radar: "RadarEnabled",
    filiais: "MultiBranchEnabled",
    niveis: "TiersEnabled",
    niveisCliente: "CustomerTiersEnabled",
    niveisEquipe: "TeamLevelsEnabled",
};

export interface SettingsContextValue {
    modulos: ModulosFlags;
    parametros: TenantParametros;
    oficina: OficinaConfig | null;
    termos: TermosConfig | null;
    chipsQueixa: string[];
    /** Flags de permissão derivadas dos parâmetros (MechanicSeesCustomerPhone…). */
    flags: PermissionFlags;
    /** true enquanto GET /api/configuracoes não respondeu pela primeira vez. */
    isLoading: boolean;
    /** true quando os parâmetros completos já vieram do servidor (antes disso são os padrões). */
    isLoaded: boolean;
    isModuleEnabled: (module: ModuleKey) => boolean;
    refresh: () => Promise<unknown>;
}

/** Decide pela flag: `comissao` exige `financeiro` ligado (DOMINIO §2.2). */
export function isModuleEnabled(modulos: ModulosFlags | null | undefined, module: ModuleKey): boolean {
    const flags = modulos ?? DEFAULT_MODULOS;
    if (module === "comissao") return !!flags.financeiro && !!flags.comissao;
    return !!flags[module];
}

const DEFAULT_VALUE: SettingsContextValue = {
    modulos: DEFAULT_MODULOS,
    parametros: DEFAULT_PARAMETROS,
    oficina: null,
    termos: null,
    chipsQueixa: [],
    flags: flagsFromParametros(DEFAULT_PARAMETROS),
    isLoading: false,
    isLoaded: false,
    isModuleEnabled: (module) => isModuleEnabled(DEFAULT_MODULOS, module),
    refresh: () => Promise.resolve(),
};

// Valor padrão em vez de erro: hooks como useOsTabs funcionam em testes e fora do AppLayout com os padrões.
const SettingsContext = createContext<SettingsContextValue>(DEFAULT_VALUE);

export const settingsQueryKey = (tenantId: string | null | undefined) => ["configuracoes", tenantId ?? null] as const;

export function SettingsProvider({ children }: { children: ReactNode }) {
    const { isAuthenticated, tenant, settings, setPermissionFlags } = useAuth();
    const tenantId = tenant?.id ?? null;

    const query = useQuery<ConfiguracoesResponse>({
        queryKey: settingsQueryKey(tenantId),
        queryFn: () => api.auth.configuracoes(),
        enabled: isAuthenticated && !!tenantId,
        // Muda pouco: 5 min; a tela de Configurações invalida ["configuracoes", tenantId] ao salvar
        staleTime: 5 * 60_000,
    });

    const data = query.data;
    // As flags do /me chegam primeiro; as de /configuracoes prevalecem quando vierem (mesma fonte, mais recente)
    const modulos = data?.modulos ?? settings.modulos;
    const parametros = useMemo(() => ({ ...DEFAULT_PARAMETROS, ...(data?.parametros ?? {}) }), [data?.parametros]);
    const flags = useMemo(() => flagsFromParametros(parametros), [parametros]);

    // As permissões em modo `f` (permissions.ts) passam a usar as flags reais do tenant
    useEffect(() => {
        if (data) setPermissionFlags(flags);
    }, [data, flags, setPermissionFlags]);

    const isModuleEnabledFn = useCallback((module: ModuleKey) => isModuleEnabled(modulos, module), [modulos]);
    const refresh = useCallback(() => query.refetch(), [query]);

    const value = useMemo<SettingsContextValue>(
        () => ({
            modulos,
            parametros,
            oficina: data?.oficina ?? null,
            termos: data?.termos ?? null,
            chipsQueixa: data?.chipsQueixa ?? [],
            flags,
            isLoading: query.isLoading,
            isLoaded: !!data,
            isModuleEnabled: isModuleEnabledFn,
            refresh,
        }),
        [modulos, parametros, data, flags, query.isLoading, isModuleEnabledFn, refresh],
    );

    return <SettingsContext.Provider value={value}>{children}</SettingsContext.Provider>;
}

export function useSettings(): SettingsContextValue {
    return useContext(SettingsContext);
}

/** Atalho: `useModuleEnabled("estoque")`. */
export function useModuleEnabled(module: ModuleKey): boolean {
    return useSettings().isModuleEnabled(module);
}
