// Rotas, item de menu e aba da OS do módulo `garantia` (PLANO §3; §3.23). O integrador importa daqui
// em `main.tsx`: `garantiaRoutes` entra dentro do <AppLayout /> e `garantiaNavItems` no
// `mergeNavItems`. O simples fato de este módulo ser importado registra a aba "Garantias" no detalhe
// da OS — `pages/os/detalhe.tsx` só LÊ o registro e nunca importa este módulo.
import type { RouteObject } from "react-router";
import { ShieldTick } from "@untitledui/icons";
import { WarrantyTab } from "@/components/features/garantia/warranty-tab";
import type { NavItem } from "@/components/features/navigation/nav-items";
import { RoleGate } from "@/components/shared/role-gate";
import { registerOsTab } from "@/lib/os-extensions";
import GarantiasPage from "@/pages/garantias/index";

/** Rota interna. Garantia não tem flag de módulo: existe em toda oficina (REQUISITOS §1). */
export const garantiaRoutes: RouteObject[] = [
    {
        path: "/garantias",
        element: (
            <RoleGate permission="garantia.ver">
                <GarantiasPage />
            </RoleGate>
        ),
    },
];

/** Mesma `key` do item base da fundação (`garantias`), então `mergeNavItems` substitui. */
export const garantiaNavItems: NavItem[] = [
    { key: "garantias", label: "Garantias", href: "/garantias", icon: ShieldTick, group: "gestao", permission: "garantia.ver" },
];

// Aba Garantias de `/os/:id` — key e ordem FIXAS (`garantias`, 80): é o contrato que o módulo `os`
// já espera (PLANO §3.23). O elemento lê o `osId` de `useParams()`, porque o registro guarda um
// ReactNode e não recebe props.
registerOsTab({
    key: "garantias",
    label: "Garantias",
    element: <WarrantyTab />,
    permission: "garantia.ver",
    order: 80,
});
