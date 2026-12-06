// Rotas e itens de menu do módulo `mensagens` (PLANO §3). O INTEGRADOR importa isto em
// src/main.tsx (MODULE_ROUTES.push(...mensagensRoutes)) e em app-layout.tsx
// (mergeNavItems(BASE_NAV_ITEMS, mensagensNavItems)).
//
// As rotas de /notificacoes vêm JUNTO daqui: o sino é do mesmo módulo.
import type { RouteObject } from "react-router";
import { Bell01, MessageChatSquare } from "@untitledui/icons";
import { type NavItem } from "@/components/features/navigation/nav-items";
import { RoleGate } from "@/components/shared/role-gate";
import MensagensPage from "@/pages/mensagens/index";
import NotificacoesPage from "@/pages/notificacoes/index";

export const mensagensRoutes: RouteObject[] = [
    {
        path: "/mensagens",
        element: (
            <RoleGate permission={["mensagens.fila", "mensagens.templates", "mensagens.regras"]}>
                <MensagensPage />
            </RoleGate>
        ),
    },
    {
        path: "/notificacoes",
        element: (
            <RoleGate permission="notificacoes.proprias">
                <NotificacoesPage />
            </RoleGate>
        ),
    },
];

export const mensagensNavItems: NavItem[] = [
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
        // O contador vem do `useUnreadCount` do notification-bell, que publica em `navBadges`.
        badge: "notificacoes",
    },
];
