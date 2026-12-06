// Rotas e item de menu do módulo `clientes` (PLANO §3). O integrador importa daqui em `main.tsx`:
// as rotas internas entram dentro do <AppLayout /> e a pública (`/p/optout/:token`) fora dele, porque
// não tem sessão nem casca de app.
import type { RouteObject } from "react-router";
import { Users01 } from "@untitledui/icons";
import { RoleGate } from "@/components/shared/role-gate";
import type { NavItem } from "@/components/features/navigation/nav-items";
import ClienteFichaPage from "@/pages/clientes/ficha";
import ClientesListaPage from "@/pages/clientes/lista";
import OptOutPage from "@/pages/public/optout";

/** Rotas internas (com sessão e AppLayout). */
export const clientesRoutes: RouteObject[] = [
    {
        path: "/clientes",
        element: (
            <RoleGate permission="clientes.ver">
                <ClientesListaPage />
            </RoleGate>
        ),
    },
    {
        path: "/clientes/:id",
        element: (
            <RoleGate permission="clientes.ver">
                <ClienteFichaPage />
            </RoleGate>
        ),
    },
];

/**
 * Rotas públicas do módulo (TELAS §3.32). Ficam separadas porque entram FORA do <AppLayout />;
 * o integrador substitui o placeholder de `/p/optout/:token` em `main.tsx` por esta.
 */
export const clientesPublicRoutes: RouteObject[] = [{ path: "/p/optout/:token", element: <OptOutPage /> }];

export const clientesNavItems: NavItem[] = [
    { key: "clientes", label: "Clientes", href: "/clientes", icon: Users01, group: "cadastros", permission: "clientes.ver" },
];
