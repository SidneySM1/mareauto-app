// Rotas e item de menu do módulo `agenda` (PLANO §3). O integrador importa daqui em main.tsx
// (`MODULE_ROUTES.push(...agendaRoutes)` e `MODULE_PUBLIC_ROUTES.push(...agendaPublicRoutes)`) e em
// nav-items.ts (`mergeNavItems(BASE, agendaNavItems)`).
// A mesma tela atende /agenda, /agenda?modo=dia&recurso=baia e /agenda?de=2026-12-12.
import { Calendar } from "@untitledui/icons";
import type { RouteObject } from "react-router";
import type { NavItem } from "@/components/features/navigation/nav-items";
import { RoleGate } from "@/components/shared/role-gate";
import AgendaPage from "@/pages/agenda/index";
import LinkPublicoPage from "@/pages/agenda/link-publico";
import AgendarPublicoPage from "@/pages/public/agendar";

export const agendaRoutes: RouteObject[] = [
    {
        path: "/agenda",
        element: (
            <RoleGate permission="agenda.ver">
                <AgendaPage />
            </RoleGate>
        ),
    },
    {
        // Seção das Configurações (AGE-06). O caminho fica sob /configuracoes porque é lá que o dono
        // a procura, mas a tela e a regra são do módulo `agenda`. `configuracoes.editar` = Dono e
        // Gerente: quem decide o que a oficina publica não é quem marca horário.
        path: "/configuracoes/link-agendamento",
        element: (
            <RoleGate permission="configuracoes.editar">
                <LinkPublicoPage />
            </RoleGate>
        ),
    },
];

/**
 * Rota pública do módulo (TELAS §3.32; AGE-06). Fica separada porque entra FORA do <AppLayout />:
 * quem abre não tem sessão nem casca de app — é o cliente da oficina vindo do Instagram ou do
 * status do WhatsApp, no celular.
 */
export const agendaPublicRoutes: RouteObject[] = [{ path: "/p/agendar/:token", element: <AgendarPublicoPage /> }];

/** Agenda fica em Operação; Mecânico e Auxiliar entram com `agenda.ver` no modo próprio (REQUISITOS §3). */
export const agendaNavItems: NavItem[] = [{ key: "agenda", label: "Agenda", href: "/agenda", icon: Calendar, group: "operacao", permission: "agenda.ver" }];
