// Itens de navegação (TELAS §1.1): lista base da fundação com TODAS as telas, agrupadas, cada uma com a
// permissão (permissions.ts), o módulo opcional (useSettings) e/ou os papéis que a veem. Só o INTEGRADOR
// edita este arquivo: ele chama `mergeNavItems(BASE_NAV_ITEMS, ...<modulo>NavItems)` com os itens que cada
// `pages/<modulo>/routes.tsx` exporta (mesma `key` substitui o item base; key nova é acrescentada).
import { type FC, useSyncExternalStore } from "react";
import {
    BankNote01,
    BarChart01,
    Bell01,
    Calendar,
    Car01,
    ClipboardCheck,
    Clock,
    Dataflow01,
    FileSearch02,
    HomeLine,
    MessageChatSquare,
    Package,
    Settings01,
    ShieldTick,
    Star01,
    Tag01,
    Target04,
    Tool02,
    User01,
    Users01,
    Users03,
} from "@untitledui/icons";
import type { UserRole } from "@/lib/api/types";
import type { PermissionInput } from "@/lib/permissions";
import type { ModuleKey } from "@/lib/settings";

export type NavGroup = "operacao" | "cadastros" | "gestao" | "comunicacao" | "administracao" | "conta";

export const NAV_GROUP_ORDER: NavGroup[] = ["operacao", "cadastros", "gestao", "comunicacao", "administracao", "conta"];

export const NAV_GROUP_LABELS: Record<NavGroup, string> = {
    operacao: "Operação",
    cadastros: "Cadastros",
    gestao: "Gestão",
    comunicacao: "Comunicação",
    administracao: "Administração",
    conta: "Conta",
};

/** Contadores que a casca resolve e injeta como badge (ex.: não lidas do sino). */
export type NavBadgeKey = "notificacoes";

export interface NavItem {
    /** Identificador estável (usado no merge e como `key` do React). */
    key: string;
    label: string;
    href: string;
    icon: FC<{ className?: string }>;
    group: NavGroup;
    /** Permissão exigida (basta uma, se array). Sem informar, só os filtros de módulo/papel se aplicam. */
    permission?: PermissionInput | readonly PermissionInput[];
    /** Só aparece com o módulo ligado. */
    module?: ModuleKey;
    /** Só para estes papéis (além da permissão). */
    roles?: readonly UserRole[];
    /** Qual contador mostrar como badge. */
    badge?: NavBadgeKey;
    /** Ordem dentro do grupo (padrão: ordem da lista × 10). */
    order?: number;
    /** Esconde na sidebar/gaveta (ex.: item só da barra inferior ou do MoreSheet). */
    hideInSidebar?: boolean;
    /** Esconde no MoreSheet do celular (itens de Operação já estão na barra inferior). */
    hideInMoreSheet?: boolean;
    /**
     * Item em destaque no menu: ganha a VARINHA em degradê à direita do rótulo (`IconeMagico`).
     * É deliberadamente raro — hoje só o Radar, que é a feature principal do sistema. Dois itens em
     * destaque não destacam nenhum. Não há fundo nem barra: fundo colorido parecia seleção e
     * competia com o item realmente ativo.
     */
    destaque?: boolean;
}

export const NOVA_ENTRADA_HREF = "/os/nova";

/** Todas as telas de TELAS §1.1 (apontam para rotas placeholder até os módulos entregarem as páginas). */
export const BASE_NAV_ITEMS: NavItem[] = [
    // RADAR PRIMEIRO, antes até do Início: é a feature que o dono quer que a equipe abra todo dia,
    // e item que se procura é item que não se usa. A ordem dentro do grupo é a ordem desta lista.
    { key: "radar", label: "Radar", href: "/radar", icon: Target04, group: "operacao", permission: "radar.ver", module: "radar", hideInMoreSheet: true, destaque: true },
    // Operação
    { key: "inicio", label: "Início", href: "/", icon: HomeLine, group: "operacao", permission: "relatorios.operacional", hideInMoreSheet: true },
    { key: "os", label: "Ordens de serviço", href: "/os", icon: ClipboardCheck, group: "operacao", permission: "os.ver", hideInMoreSheet: true },
    // Pátio: Mecânico/Auxiliar (os.ver p), Recepção em leitura, Gerente e Dono (execucao.patio_geral)
    {
        key: "patio",
        label: "Pátio",
        href: "/patio",
        icon: Tool02,
        group: "operacao",
        roles: ["Owner", "Manager", "Receptionist", "Mechanic", "MechanicAssistant"],
    },
    { key: "agenda", label: "Agenda", href: "/agenda", icon: Calendar, group: "operacao", permission: "agenda.ver" },
    // Cadastros
    { key: "clientes", label: "Clientes", href: "/clientes", icon: Users01, group: "cadastros", permission: "clientes.ver" },
    { key: "veiculos", label: "Veículos", href: "/veiculos", icon: Car01, group: "cadastros", permission: "veiculos.ver" },
    { key: "catalogo", label: "Catálogo", href: "/catalogo", icon: Tag01, group: "cadastros", permission: "catalogo.ver" },
    // Gestão
    { key: "estoque", label: "Estoque", href: "/estoque", icon: Package, group: "gestao", permission: "estoque.ver", module: "estoque" },
    { key: "financeiro", label: "Financeiro", href: "/financeiro", icon: BankNote01, group: "gestao", permission: "financeiro.ver", module: "financeiro" },
    { key: "garantias", label: "Garantias", href: "/garantias", icon: ShieldTick, group: "gestao", permission: "garantia.ver" },
    { key: "lembretes", label: "Lembretes", href: "/lembretes", icon: Clock, group: "gestao", permission: "lembretes.ver" },
    { key: "pesquisas", label: "Satisfação", href: "/pesquisas", icon: Star01, group: "gestao", permission: "pesquisa.ver", module: "pesquisa" },
    { key: "relatorios", label: "Relatórios", href: "/relatorios", icon: BarChart01, group: "gestao", permission: "relatorios.gerencial" },
    // Comunicação
    {
        key: "mensagens",
        label: "Mensagens",
        href: "/mensagens",
        icon: MessageChatSquare,
        group: "comunicacao",
        permission: ["mensagens.fila", "mensagens.templates", "mensagens.regras"],
    },
    {
        key: "notificacoes",
        label: "Notificações",
        href: "/notificacoes",
        icon: Bell01,
        group: "comunicacao",
        permission: "notificacoes.proprias",
        badge: "notificacoes",
    },
    // Administração
    { key: "equipe", label: "Equipe", href: "/equipe", icon: Users03, group: "administracao", permission: "equipe.ver" },
    { key: "integracoes", label: "Integrações", href: "/integracoes", icon: Dataflow01, group: "administracao", permission: "integracoes.ver" },
    { key: "configuracoes", label: "Configurações", href: "/configuracoes", icon: Settings01, group: "administracao", permission: "configuracoes.editar" },
    { key: "auditoria", label: "Auditoria", href: "/auditoria", icon: FileSearch02, group: "administracao", permission: "auditoria.ver" },
    // Conta (só no MoreSheet e no AccountCard)
    { key: "perfil", label: "Perfil", href: "/perfil", icon: User01, group: "conta", hideInSidebar: true },
];

/**
 * Funde a lista base com os itens dos módulos: mesma `key` substitui (o módulo pode trocar ícone/rótulo/permissão),
 * key nova entra no grupo informado. Ordena por grupo e `order`.
 */
export function mergeNavItems(...lists: (NavItem | NavItem[] | undefined | null)[]): NavItem[] {
    const byKey = new Map<string, NavItem & { index: number }>();
    let index = 0;
    for (const list of lists) {
        if (!list) continue;
        for (const item of Array.isArray(list) ? list : [list]) {
            const existing = byKey.get(item.key);
            byKey.set(item.key, { ...existing, ...item, index: existing?.index ?? index++ });
        }
    }
    return [...byKey.values()]
        .sort((a, b) => {
            const groupDiff = NAV_GROUP_ORDER.indexOf(a.group) - NAV_GROUP_ORDER.indexOf(b.group);
            if (groupDiff !== 0) return groupDiff;
            return (a.order ?? a.index * 10) - (b.order ?? b.index * 10);
        })
        .map(({ index: _index, ...item }) => item);
}

export interface NavAccess {
    role: UserRole | null;
    can: (chave: PermissionInput) => boolean;
    isModuleEnabled: (module: ModuleKey) => boolean;
}

/** Remove o que o usuário não pode ver (permissão, flag de módulo, papel). */
export function filterNavItems(items: NavItem[], access: NavAccess): NavItem[] {
    return items.filter((item) => {
        if (item.module && !access.isModuleEnabled(item.module)) return false;
        if (item.roles && (!access.role || !item.roles.includes(access.role))) return false;
        if (item.permission) {
            const keys = Array.isArray(item.permission) ? item.permission : [item.permission as PermissionInput];
            if (!keys.some((key) => access.can(key))) return false;
        }
        return true;
    });
}

export interface NavGroupItems {
    group: NavGroup;
    label: string;
    items: NavItem[];
}

/** Agrupa (na ordem dos grupos) já descartando grupos vazios. */
export function groupNavItems(items: NavItem[]): NavGroupItems[] {
    return NAV_GROUP_ORDER.map((group) => ({ group, label: NAV_GROUP_LABELS[group], items: items.filter((item) => item.group === group) })).filter(
        (g) => g.items.length > 0,
    );
}

/** Item ativo: igualdade exata para "/" e prefixo para as demais rotas. */
export function isNavItemActive(href: string, pathname: string): boolean {
    if (href === "/") return pathname === "/";
    return pathname === href || pathname.startsWith(`${href}/`);
}

// ── Contadores (badges) ────────────────────────────────────────────────────
// O módulo `mensagens` (sino) publica o total de não lidas com `navBadges.set("notificacoes", n)`; a casca
// (sidebar, MoreSheet, item "Mais") lê com `useNavBadges()`. Assim o módulo não precisa editar o layout.
type NavBadges = Partial<Record<NavBadgeKey, number>>;
let badgeState: NavBadges = {};
const badgeListeners = new Set<() => void>();

export const navBadges = {
    set(key: NavBadgeKey, count: number) {
        if (badgeState[key] === count) return;
        badgeState = { ...badgeState, [key]: count };
        badgeListeners.forEach((listener) => listener());
    },
    get: () => badgeState,
    subscribe(listener: () => void) {
        badgeListeners.add(listener);
        return () => badgeListeners.delete(listener);
    },
};

export function useNavBadges(): NavBadges {
    return useSyncExternalStore(navBadges.subscribe, navBadges.get, navBadges.get);
}
