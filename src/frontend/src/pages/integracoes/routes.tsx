// Rotas e item de menu do módulo `integracoes` (PLANO §3). O integrador importa isto em
// `main.tsx` e mescla `integracoesNavItems` em `nav-items.ts`; nada aqui edita arquivo de outro
// módulo. Só Dono e Gerente (`integracoes.ver`, REQUISITOS §3).
import type { RouteObject } from "react-router";
import { Dataflow01 } from "@untitledui/icons";
import { RoleGate } from "@/components/shared/role-gate";
import IntegracoesPage from "./index";

export const integracoesRoutes: RouteObject[] = [
    {
        path: "/integracoes",
        element: (
            <RoleGate permission="integracoes.ver">
                <IntegracoesPage />
            </RoleGate>
        ),
    },
];

export const integracoesNavItems = [
    {
        key: "integracoes",
        label: "Integrações",
        href: "/integracoes",
        icon: Dataflow01,
        group: "administracao" as const,
        permission: "integracoes.ver",
        order: 20,
    },
];
