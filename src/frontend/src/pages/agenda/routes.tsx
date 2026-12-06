// Rotas e item de menu do módulo `agenda` (PLANO §3). O integrador importa daqui em main.tsx
// (`MODULE_ROUTES.push(...agendaRoutes)`) e em nav-items.ts (`mergeNavItems(BASE, agendaNavItems)`).
// A mesma tela atende /agenda, /agenda?modo=dia&recurso=baia e /agenda?de=2026-12-12.
import type { RouteObject } from "react-router";
import { Calendar } from "@untitledui/icons";
import type { NavItem } from "@/components/features/navigation/nav-items";
import { RoleGate } from "@/components/shared/role-gate";
import AgendaPage from "@/pages/agenda/index";

export const agendaRoutes: RouteObject[] = [
    {
        path: "/agenda",
        element: (
            <RoleGate permission="agenda.ver">
                <AgendaPage />
            </RoleGate>
        ),
    },
];

/** Agenda fica em Operação; Mecânico e Auxiliar entram com `agenda.ver` no modo próprio (REQUISITOS §3). */
export const agendaNavItems: NavItem[] = [
    { key: "agenda", label: "Agenda", href: "/agenda", icon: Calendar, group: "operacao", permission: "agenda.ver" },
];
