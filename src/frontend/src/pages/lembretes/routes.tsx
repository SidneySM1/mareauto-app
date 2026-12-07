// Rotas e item de menu do módulo `lembretes` (PLANO §3; §3.12). O integrador importa daqui em
// `main.tsx`: `lembretesRoutes` entra dentro do <AppLayout /> e `lembretesNavItems` no
// `mergeNavItems`.
//
// Lembretes não tem flag de módulo: existe em toda oficina (REQUISITOS §1) e é o que faz a
// manutenção preventiva virar faturamento em vez de relatório.
//
// Nenhuma aba de OS é registrada por este módulo: o lembrete não é um pedaço da ordem de serviço, e
// a fila é lida pela tela própria e pela ficha do cliente (que consulta a mesma rota com `clienteId`).
import type { RouteObject } from "react-router";
import { Bell03 } from "@untitledui/icons";
import type { NavItem } from "@/components/features/navigation/nav-items";
import { RoleGate } from "@/components/shared/role-gate";
import LembretesPage from "@/pages/lembretes/index";

export const lembretesRoutes: RouteObject[] = [
    {
        path: "/lembretes",
        element: (
            <RoleGate permission="lembretes.ver">
                <LembretesPage />
            </RoleGate>
        ),
    },
];

/** Mesma `key` do item base da fundação (`lembretes`), então `mergeNavItems` substitui. */
export const lembretesNavItems: NavItem[] = [
    { key: "lembretes", label: "Lembretes", href: "/lembretes", icon: Bell03, group: "gestao", permission: "lembretes.ver" },
];
