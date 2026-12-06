// Rotas e item de menu do módulo `pesquisa` (PLANO §3). O integrador importa daqui em `main.tsx`:
// a interna entra dentro do <AppLayout /> e a pública (`/p/pesquisa/:token`) FORA dele, porque não
// tem sessão nem casca de app (o cliente da oficina abre pelo WhatsApp).
import type { RouteObject } from "react-router";
import { Star01 } from "@untitledui/icons";
import { RoleGate } from "@/components/shared/role-gate";
import type { NavItem } from "@/components/features/navigation/nav-items";
import PesquisasPage from "@/pages/pesquisas/index";
import PesquisaPublicaPage from "@/pages/public/pesquisa";

/** Rotas internas (com sessão e AppLayout). A flag `pesquisa` desliga a tela junto com a API. */
export const pesquisaRoutes: RouteObject[] = [
    {
        path: "/pesquisas",
        element: (
            <RoleGate permission="pesquisa.ver" module="pesquisa">
                <PesquisasPage />
            </RoleGate>
        ),
    },
];

/**
 * Rotas públicas do módulo (TELAS §3.32). Ficam separadas porque entram FORA do <AppLayout />;
 * o integrador substitui o placeholder de `/p/pesquisa/:token` em `main.tsx` por esta.
 */
export const pesquisaPublicRoutes: RouteObject[] = [{ path: "/p/pesquisa/:token", element: <PesquisaPublicaPage /> }];

/** Mesma `key` do placeholder da base (`pesquisas`), então `mergeNavItems` substitui. */
export const pesquisaNavItems: NavItem[] = [
    { key: "pesquisas", label: "Satisfação", href: "/pesquisas", icon: Star01, group: "gestao", permission: "pesquisa.ver", module: "pesquisa" },
];
