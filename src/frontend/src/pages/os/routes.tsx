// Rotas e item de menu do módulo `os` (PLANO §3). O integrador importa daqui em `main.tsx`:
//   MODULE_ROUTES.push(...osRoutes)            → dentro do <AppLayout />
//   MODULE_PUBLIC_ROUTES.push(...osPublicRoutes) → FORA do AppLayout (sem sessão)
//   mergeNavItems(BASE_NAV_ITEMS, osNavItems)  → sidebar/MoreSheet
//
// `/os/nova` vem ANTES de `/os/:id` para "nova" não ser lido como id. Mesma regra para `/os/kanban`.
// As rotas públicas `/p/os/*` ficam num export separado porque não têm casca de app nem sessão.
import type { RouteObject } from "react-router";
import { ClipboardCheck } from "@untitledui/icons";
import { RoleGate } from "@/components/shared/role-gate";
import type { NavItem } from "@/components/features/navigation/nav-items";
import OsCheckinPage from "@/pages/os/checkin";
import OsDetalhePage from "@/pages/os/detalhe";
import OsEntregaPage from "@/pages/os/entrega";
import OsImprimirPage from "@/pages/os/imprimir";
import OsKanbanPage from "@/pages/os/kanban";
import OsListaPage from "@/pages/os/lista";
import OsNovaEntradaPage from "@/pages/os/nova-entrada";
import PublicOsAcompanhamentoPage from "@/pages/public/os-acompanhamento";
import PublicOsImprimirPage from "@/pages/public/os-imprimir";

/** Rotas internas (com sessão e AppLayout). Cada uma já vem com o RoleGate da sua permissão. */
export const osRoutes: RouteObject[] = [
    {
        path: "/os",
        element: (
            <RoleGate permission="os.ver">
                <OsListaPage />
            </RoleGate>
        ),
    },
    {
        // Antes de "/os/:id": "nova" e "kanban" não são ids.
        path: "/os/nova",
        element: (
            <RoleGate permission="os.criar">
                <OsNovaEntradaPage />
            </RoleGate>
        ),
    },
    {
        path: "/os/kanban",
        element: (
            <RoleGate permission="os.ver">
                <OsKanbanPage />
            </RoleGate>
        ),
    },
    {
        path: "/os/:id",
        element: (
            <RoleGate permission="os.ver">
                <OsDetalhePage />
            </RoleGate>
        ),
    },
    {
        path: "/os/:id/checkin",
        element: (
            <RoleGate permission="os.checkin">
                <OsCheckinPage />
            </RoleGate>
        ),
    },
    {
        path: "/os/:id/entrega",
        element: (
            <RoleGate permission="os.entregar">
                <OsEntregaPage />
            </RoleGate>
        ),
    },
    {
        path: "/os/:id/imprimir",
        element: (
            <RoleGate permission="os.ver">
                <OsImprimirPage />
            </RoleGate>
        ),
    },
];

/**
 * Rotas públicas (TELAS §3.32): sem sessão, FORA do <AppLayout />. O integrador substitui por estas os
 * placeholders de `/p/os/:token` e `/p/os/:token/imprimir` em `main.tsx`.
 * `/p/os/:token/orcamento` é do módulo `orcamento`.
 */
export const osPublicRoutes: RouteObject[] = [
    { path: "/p/os/:token", element: <PublicOsAcompanhamentoPage /> },
    { path: "/p/os/:token/imprimir", element: <PublicOsImprimirPage /> },
];

/** Mesma `key` do item base ("os"): substitui o placeholder da fundação em `nav-items.ts`. */
export const osNavItems: NavItem[] = [
    {
        key: "os",
        label: "Ordens de serviço",
        href: "/os",
        icon: ClipboardCheck,
        group: "operacao",
        permission: "os.ver",
        hideInMoreSheet: true,
    },
];
