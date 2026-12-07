// Rotas e item de menu do módulo `radar` (PLANO §3; §3.13). O integrador importa daqui em
// `main.tsx`: `radarRoutes` entra dentro do <AppLayout /> e `radarNavItems` no `mergeNavItems`.
//
// O item de menu já existe na lista base da fundação com a key `radar` (ícone Target04, grupo
// Operação, `module: "radar"`, e o destaque com o degradê na sidebar e no botão central da barra
// inferior). Este arquivo o SUBSTITUI pela mesma key, mantendo tudo isso e sem duplicar o item.
//
// `/radar` é rota de TELA CHEIA: a lista `FULLSCREEN_ROUTE_PATTERNS` da fundação já a inclui, então
// o header do celular e a barra inferior se escondem sozinhos — o deck ocupa a tela toda.
import type { RouteObject } from "react-router";
import { Target04 } from "@untitledui/icons";
import type { NavItem } from "@/components/features/navigation/nav-items";
import { RoleGate } from "@/components/shared/role-gate";
import RadarPage from "@/pages/radar/index";

export const radarRoutes: RouteObject[] = [
    {
        path: "/radar",
        element: (
            // Permissão + flag de módulo: sem o módulo ligado a rota mostra "Sem acesso" em vez de
            // uma tela que chamaria a API para receber 403 modulo_desligado.
            <RoleGate permission="radar.ver" module="radar">
                <RadarPage />
            </RoleGate>
        ),
    },
];

/** Mesma `key` do item base da fundação (`radar`), então `mergeNavItems` substitui. */
export const radarNavItems: NavItem[] = [
    {
        key: "radar",
        label: "Radar",
        href: "/radar",
        icon: Target04,
        group: "operacao",
        permission: "radar.ver",
        module: "radar",
        // Já está na barra inferior do celular (botão central elevado): repetir no "Mais" seria ruído.
        hideInMoreSheet: true,
    },
];
