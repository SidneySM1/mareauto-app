// Rotas e item de menu do módulo `veiculos` (PLANO §3). O integrador importa daqui em `main.tsx`
// (`MODULE_ROUTES.push(...veiculosRoutes)`) e em `nav-items.ts` (`mergeNavItems(BASE_NAV_ITEMS, veiculosNavItems)`).
// As rotas já vêm com RoleGate: `/veiculos/novo` exige `veiculos.editar`, o resto `veiculos.ver`.
import type { RouteObject } from "react-router";
import { Car01 } from "@untitledui/icons";
import { RoleGate } from "@/components/shared/role-gate";
import type { NavItem } from "@/components/features/navigation/nav-items";
import VeiculoFichaPage from "@/pages/veiculos/ficha";
import VeiculosListaPage from "@/pages/veiculos/lista";
import VeiculoNovoPage from "@/pages/veiculos/novo";

export const veiculosRoutes: RouteObject[] = [
    {
        path: "/veiculos",
        element: (
            <RoleGate permission="veiculos.ver">
                <VeiculosListaPage />
            </RoleGate>
        ),
    },
    {
        // Antes de "/veiculos/:id" para "novo" não ser lido como id.
        path: "/veiculos/novo",
        element: (
            <RoleGate permission="veiculos.editar">
                <VeiculoNovoPage />
            </RoleGate>
        ),
    },
    {
        path: "/veiculos/:id",
        element: (
            <RoleGate permission="veiculos.ver">
                <VeiculoFichaPage />
            </RoleGate>
        ),
    },
];

export const veiculosNavItems: NavItem[] = [
    {
        key: "veiculos",
        label: "Veículos",
        href: "/veiculos",
        icon: Car01,
        group: "cadastros",
        permission: "veiculos.ver",
    },
];
