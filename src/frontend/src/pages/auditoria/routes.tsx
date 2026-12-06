// Rotas e item de menu do módulo `auditoria` (PLANO §3). O integrador importa daqui em `main.tsx`
// (`MODULE_ROUTES.push(...auditoriaRoutes)`) e em `nav-items.ts`
// (`mergeNavItems(BASE_NAV_ITEMS, auditoriaNavItems)`); nada mais é editado fora deste módulo.
import type { RouteObject } from "react-router";
import { FileSearch02 } from "@untitledui/icons";
import { RoleGate } from "@/components/shared/role-gate";
import type { NavItem } from "@/components/features/navigation/nav-items";
import AuditoriaPage from "@/pages/auditoria/index";

/** `auditoria.ver` é de Dono e Gerente (REQUISITOS §3); sem a chave o RoleGate manda a /sem-acesso. */
export const auditoriaRoutes: RouteObject[] = [
    {
        path: "/auditoria",
        element: (
            <RoleGate permission="auditoria.ver">
                <AuditoriaPage />
            </RoleGate>
        ),
    },
];

/** Mesma `key` do item base da fundação: substitui o placeholder em vez de criar um item repetido. */
export const auditoriaNavItems: NavItem[] = [
    {
        key: "auditoria",
        label: "Auditoria",
        href: "/auditoria",
        icon: FileSearch02,
        group: "administracao",
        permission: "auditoria.ver",
    },
];
