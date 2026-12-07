// Rotas e item de menu do módulo `tecnico` (biblioteca técnica, API.md §26; PLANO §3).
// O integrador importa daqui em `main.tsx`: `tecnicoRoutes` entra dentro do <AppLayout /> e
// `tecnicoNavItems` no `mergeNavItems`.
//
// Uma rota só. O módulo é usado quase todo pela GAVETA (`ManuaisSheet`), aberta do cabeçalho da OS e
// da ficha do veículo — é lá que o mecânico está quando precisa do diagrama. Esta tela é a gestão do
// acervo: ver tudo, corrigir o recorte de um link que estava aparecendo no carro errado, arquivar o
// que morreu. Quem precisa dela é quem cura, não quem usa.
//
// Sem flag de módulo (API.md §26): não custa nada ligado e não há o que configurar. O item de menu
// vai para o grupo "cadastros" porque é isso que a tela é — um cadastro que a oficina mantém —, e
// não para "operação", que é onde a gaveta já aparece a partir da OS.
//
// NENHUMA aba de OS é registrada aqui: a biblioteca técnica não é um pedaço da ordem de serviço. O
// integrador põe o botão "Manuais e diagramas" no CABEÇALHO da OS e na ficha do veículo, abrindo a
// gaveta — uma aba a mais na OS empurraria para o fim justamente o que se consulta no meio do
// serviço.
import { BookOpen01 } from "@untitledui/icons";
import type { RouteObject } from "react-router";
import type { NavItem } from "@/components/features/navigation/nav-items";
import { RoleGate } from "@/components/shared/role-gate";
import TecnicoPage from "@/pages/tecnico/index";

export const tecnicoRoutes: RouteObject[] = [
    {
        path: "/tecnico",
        element: (
            <RoleGate permission="tecnico.ver">
                <TecnicoPage />
            </RoleGate>
        ),
    },
];

/**
 * `tecnico.ver` e não `tecnico.editar`: o auxiliar consulta o acervo, e esconder a tela de quem
 * consulta faria o módulo existir só para quem cura. A tela já desabilita o que ele não pode fazer.
 */
export const tecnicoNavItems: NavItem[] = [
    {
        key: "tecnico",
        label: "Biblioteca técnica",
        href: "/tecnico",
        icon: BookOpen01,
        group: "cadastros",
        permission: "tecnico.ver",
    },
];
