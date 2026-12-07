// Rotas, item de menu e ABA DA OS do módulo `execucao` (PLANO §3.8). O integrador importa daqui em
// `main.tsx` (`MODULE_ROUTES.push(...execucaoRoutes)`) e em `nav-items.ts`
// (`mergeNavItems(BASE, execucaoNavItems)`).
//
// O `registerOsTab` acontece NO NÍVEL DO MÓDULO (fora de componente): basta `main.tsx` importar este
// arquivo para a aba "Execução" existir em `/os/:id`. É assim que o módulo `os` continua compilando
// isolado — ele só lê `useOsTabs()` e nunca importa este módulo (PLANO §3.23).
import type { RouteObject } from "react-router";
import { Tool02 } from "@untitledui/icons";
import { ExecucaoTab } from "@/components/features/execucao/execucao-tab";
import type { NavItem } from "@/components/features/navigation/nav-items";
import { RoleGate } from "@/components/shared/role-gate";
import { registerOsTab } from "@/lib/os-extensions";
import PedidosDePecaPage from "@/pages/execucao/pedidos-peca";
import PatioPage from "@/pages/patio/index";

// Aba "Execução" em /os/:id — chave e ordem fixadas em PLANO §3.8 e §3.23 (o `os` já espera 30).
registerOsTab({
    key: "execucao",
    label: "Execução",
    element: <ExecucaoTab />,
    // Quem enxerga a OS enxerga a aba; cada ação dentro dela refina a permissão (apontar, checklist,
    // pedir peça, marcar pronto). Esconder a aba inteira tiraria do mecânico a leitura do seu serviço.
    permission: "os.ver",
    order: 30,
});

export const execucaoRoutes: RouteObject[] = [
    {
        path: "/patio",
        element: (
            // Mecânico/Auxiliar entram por `os.ver` (modo próprio); Recepção, Gerente e Dono pelo
            // `execucao.patio_geral` — basta uma das duas (TELAS §3.3).
            <RoleGate permission={["execucao.patio_geral", "os.ver"]}>
                <PatioPage />
            </RoleGate>
        ),
    },
    {
        path: "/patio/pedidos",
        element: (
            <RoleGate permission="execucao.separar_peca">
                <PedidosDePecaPage />
            </RoleGate>
        ),
    },
];

/** Pátio fica em Operação; a key `patio` substitui o placeholder da base (TELAS §1.1). */
export const execucaoNavItems: NavItem[] = [
    {
        key: "patio",
        label: "Pátio",
        href: "/patio",
        icon: Tool02,
        group: "operacao",
        permission: ["execucao.patio_geral", "os.ver"],
        roles: ["Owner", "Manager", "Receptionist", "Mechanic", "MechanicAssistant"],
        hideInMoreSheet: true,
    },
];
