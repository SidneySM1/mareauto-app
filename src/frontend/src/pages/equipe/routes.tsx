// Rotas e itens de menu do módulo `equipe` (PLANO §3). O INTEGRADOR importa daqui em `src/main.tsx`
// (`MODULE_ROUTES.push(...equipeRoutes)`) e em `nav-items.ts` (`mergeNavItems(BASE_NAV_ITEMS, ...equipeNavItems)`).
// As `key` dos itens são as mesmas da lista base da fundação ("equipe" e "perfil"), então o merge
// substitui os placeholders em vez de duplicar.
import type { RouteObject } from "react-router";
import { User01, Users03 } from "@untitledui/icons";
import { RoleGate } from "@/components/shared/role-gate";
import type { NavItem } from "@/components/features/navigation/nav-items";
import EquipeListaPage from "@/pages/equipe/lista";
import PerfilPage from "@/pages/equipe/perfil";

export const equipeRoutes: RouteObject[] = [
    {
        path: "/equipe",
        element: (
            // Owner e Manager (REQUISITOS §3: `equipe.ver`). Sem permissão vai para /sem-acesso.
            <RoleGate permission="equipe.ver">
                <EquipeListaPage />
            </RoleGate>
        ),
    },
    {
        // O próprio perfil é de todo mundo: sem RoleGate.
        path: "/perfil",
        element: <PerfilPage />,
    },
];

export const equipeNavItems: NavItem[] = [
    {
        key: "equipe",
        label: "Equipe",
        href: "/equipe",
        icon: Users03,
        group: "administracao",
        permission: "equipe.ver",
    },
    {
        key: "perfil",
        label: "Perfil",
        href: "/perfil",
        icon: User01,
        group: "conta",
        // Fica no MoreSheet e no AccountCard; na sidebar o acesso é pelo rodapé da conta (TELAS §1.1).
        hideInSidebar: true,
    },
];
