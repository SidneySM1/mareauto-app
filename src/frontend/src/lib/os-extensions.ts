// Registro de slots da OS (PLANO §3.23): resolve a dependência `os` → outros módulos sem import cruzado.
// Cada `pages/<modulo>/routes.tsx` registra as suas abas/passos ao ser importado pelo main.tsx:
//   registerOsTab({ key: "orcamento", label: "Orçamento", element: <QuoteTab/>, permission: "os.ver", order: 20 })
//   registerDeliveryStep({ key: "pagamento", label: "Pagamento", element: <PaymentStep/>, order: 20 })
// `pages/os/detalhe.tsx` e `pages/os/entrega.tsx` só leem `useOsTabs()`/`useDeliverySteps()`: aba/passo
// ausente não renderiza; sem o passo Pagamento, a entrega mostra o toggle informativo.
// Ordens sugeridas: Resumo 10 · Orçamento 20 · Execução 30 · Fotos 40 · Histórico 50 · Mensagens 60 ·
// Financeiro 70 · Garantias 80. Passos da entrega: Conferência 10 · Pagamento 20 · Termo e assinatura 30.
import { type ReactNode, useMemo, useSyncExternalStore } from "react";
import { useAuth } from "@/lib/auth";
import type { PermissionContext, PermissionInput } from "@/lib/permissions";
import { type ModuleKey, useSettings } from "@/lib/settings";

interface Slot {
    /** Identificador estável (também usado em `?aba=` / `?passo=`). */
    key: string;
    label: string;
    /** Conteúdo renderizado dentro da aba/passo. Recebe o contexto da OS via hooks/params da rota, não por props. */
    element: ReactNode;
    /** Esconde quando o usuário não tem a permissão (qualquer uma, se array). */
    permission?: PermissionInput | PermissionInput[];
    /** Esconde quando o módulo está desligado (`useSettings().isModuleEnabled`). */
    module?: ModuleKey;
    order: number;
}

export interface OsTab extends Slot {
    /** Ícone opcional para as abas roláveis no mobile. */
    icon?: ReactNode;
    /** Contador opcional ao lado do rótulo (ex.: itens pendentes), resolvido por quem registra. */
    badge?: ReactNode;
}

export interface DeliveryStep extends Slot {
    /** Passo que pode ser pulado (ex.: pagamento com "Pagar depois"). */
    optional?: boolean;
}

type Listener = () => void;

function createRegistry<T extends Slot>(name: string) {
    let items: T[] = [];
    const listeners = new Set<Listener>();

    const notify = () => listeners.forEach((listener) => listener());
    const sorted = (list: T[]) => [...list].sort((a, b) => a.order - b.order || a.key.localeCompare(b.key));

    return {
        register(item: T) {
            if (!item.key) throw new Error(`[os-extensions] ${name} sem key`);
            // Registrar de novo a mesma key (HMR, import duplo) substitui em vez de duplicar
            items = sorted([...items.filter((existing) => existing.key !== item.key), item]);
            notify();
            return () => {
                items = items.filter((existing) => existing.key !== item.key);
                notify();
            };
        },
        unregister(key: string) {
            items = items.filter((existing) => existing.key !== key);
            notify();
        },
        getAll: () => items,
        subscribe(listener: Listener) {
            listeners.add(listener);
            return () => listeners.delete(listener);
        },
        /** Só para testes. */
        reset() {
            items = [];
            notify();
        },
    };
}

const tabs = createRegistry<OsTab>("aba");
const steps = createRegistry<DeliveryStep>("passo");

/** Registra uma aba em `/os/:id`. Devolve a função que remove o registro. */
export function registerOsTab(tab: OsTab) {
    return tabs.register(tab);
}

/** Registra um passo em `/os/:id/entrega`. Devolve a função que remove o registro. */
export function registerDeliveryStep(step: DeliveryStep) {
    return steps.register(step);
}

export const unregisterOsTab = (key: string) => tabs.unregister(key);
export const unregisterDeliveryStep = (key: string) => steps.unregister(key);

/** Registros brutos (sem filtro de permissão/flag) — para testes e diagnósticos. */
export const getRegisteredOsTabs = () => tabs.getAll();
export const getRegisteredDeliverySteps = () => steps.getAll();
export const resetOsExtensions = () => {
    tabs.reset();
    steps.reset();
};

function useFilteredSlots<T extends Slot>(registry: ReturnType<typeof createRegistry<T>>, ctx?: PermissionContext): T[] {
    const all = useSyncExternalStore(registry.subscribe, registry.getAll, registry.getAll);
    const { can } = useAuth();
    const { isModuleEnabled } = useSettings();

    return useMemo(
        () =>
            all.filter((slot) => {
                if (slot.module && !isModuleEnabled(slot.module)) return false;
                if (!slot.permission) return true;
                const keys = Array.isArray(slot.permission) ? slot.permission : [slot.permission];
                return keys.some((key) => can(key, ctx));
            }),
        [all, can, isModuleEnabled, ctx],
    );
}

/** Abas de `/os/:id` filtradas por permissão (permissions.ts) e flag de módulo (useSettings), ordenadas. */
export function useOsTabs(ctx?: PermissionContext): OsTab[] {
    return useFilteredSlots(tabs, ctx);
}

/** Passos de `/os/:id/entrega` filtrados e ordenados. */
export function useDeliverySteps(ctx?: PermissionContext): DeliveryStep[] {
    return useFilteredSlots(steps, ctx);
}
