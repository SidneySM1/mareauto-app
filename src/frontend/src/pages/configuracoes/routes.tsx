// Rotas e item de menu do módulo `configuracoes` (PLANO §3). O integrador importa isto em
// `main.tsx` (`...configuracoesRoutes` em MODULE_ROUTES, apagando o placeholder
// `<Route path="/configuracoes" element={gate(ph("Configurações"), …)} />`) e mescla
// `configuracoesNavItems` em `nav-items.ts`.
//
// Uma rota só: as oito abas vivem na query (`/configuracoes?aba=modulos`), e não em rotas filhas,
// porque o deep link que já existe no código aponta para lá — `plan-table.tsx` manda para
// `/configuracoes?aba=manutencao`, e o alerta de regra do Radar (`radar.rule_review`) usa o mesmo
// formato. Virar `/configuracoes/manutencao` quebraria os dois sem erro de compilação.
//
// `configuracoes.editar` cobre Dono e Gerente (REQUISITOS §3). A aba Módulos exige
// `configuracoes.modulos` (só Dono) e é a própria página que a desabilita — um RoleGate na rota
// trancaria a tela inteira para o Gerente, que precisa das outras sete abas.
import type { RouteObject } from "react-router";
import { Settings01 } from "@untitledui/icons";
import { RoleGate } from "@/components/shared/role-gate";
import type { NavItem } from "@/components/features/navigation/nav-items";
import ConfiguracoesPage from "./index";

export const configuracoesRoutes: RouteObject[] = [
    {
        path: "/configuracoes",
        element: (
            <RoleGate permission="configuracoes.editar">
                <ConfiguracoesPage />
            </RoleGate>
        ),
    },
];

export const configuracoesNavItems: NavItem[] = [
    {
        key: "configuracoes",
        label: "Configurações",
        href: "/configuracoes",
        icon: Settings01,
        group: "administracao",
        permission: "configuracoes.editar",
        // Sem `order` de propósito: a `key` é a mesma da lista base, e o merge preserva o índice da
        // base — o item continua entre Integrações e Auditoria, onde TELAS §1.1 o desenha. Forçar
        // um `order` aqui o jogaria para cima de Equipe.
    },
];
