// Rotas e item de menu do módulo `catalogo` (PLANO §3). O integrador importa daqui em main.tsx
// (`MODULE_ROUTES.push(...catalogoRoutes)`) e em nav-items.ts (`mergeNavItems(BASE, catalogoNavItems)`).
// A mesma tela atende /catalogo e /catalogo?aba=fornecedores (atalho do Estoque).
import type { RouteObject } from "react-router";
import { Tag01 } from "@untitledui/icons";
import type { NavItem } from "@/components/features/navigation/nav-items";
import { RoleGate } from "@/components/shared/role-gate";
import CatalogoPage from "@/pages/catalogo/index";

export const catalogoRoutes: RouteObject[] = [
    {
        path: "/catalogo",
        element: (
            <RoleGate permission="catalogo.ver">
                <CatalogoPage />
            </RoleGate>
        ),
    },
];

/** Catálogo fica em Cadastros; todos os papéis têm `catalogo.ver` (REQUISITOS §3). */
export const catalogoNavItems: NavItem[] = [
    { key: "catalogo", label: "Catálogo", href: "/catalogo", icon: Tag01, group: "cadastros", permission: "catalogo.ver" },
];
