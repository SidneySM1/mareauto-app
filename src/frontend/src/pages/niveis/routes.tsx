// Rotas do módulo `niveis` (PLANO §3). O integrador importa isto em `main.tsx`
// (`MODULE_ROUTES.push(...niveisRoutes)`).
//
// UMA ROTA SÓ, e sem item de menu — de propósito:
//
//  · a tela é uma seção de Configurações (TELAS §3.29 lista "Níveis" entre as abas), então o caminho
//    é `/configuracoes/niveis` e quem chega aqui vem de Configurações. Um item novo na sidebar
//    criaria uma quinta entrada em "Administração" que TELAS §1.1 não desenha;
//  · as duas abas vivem na query (`?aba=equipe`) e não em rotas filhas, porque a notificação de
//    queda pendente vai apontar para `/configuracoes/niveis?aba=equipe` — o mesmo formato que
//    `/configuracoes?aba=manutencao` já usa no código.
//
// A GUARDA É `niveis.editar` (Dono e Gerente), e não `niveis.ver`. `niveis.ver` é a permissão de VER
// O SELO — quase todo papel a tem, e a recepção que entrasse aqui com ela veria uma tela cujo
// primeiro `GET` (`/niveis/cliente/config`, régua, API §25.1) responde 403. A tela ainda checa a
// permissão por dentro, para o caso de alguém afrouxar a guarda.
//
// Não há rota pública: nível nunca aparece em `/p/*` (NIV-08).
import { Award01 } from "@untitledui/icons";
import type { RouteObject } from "react-router";
import { Button } from "@/components/base/buttons/button";
import { RoleGate } from "@/components/shared/role-gate";
import NiveisPage from "./index";

export const niveisRoutes: RouteObject[] = [
    {
        path: "/configuracoes/niveis",
        element: (
            <RoleGate permission="niveis.editar">
                <NiveisPage />
            </RoleGate>
        ),
    },
];

/**
 * Atalho para a tela, no molde do `LinkPublicoAtalho` da agenda: a aba Módulos (ou a de Atendimento)
 * de Configurações renderiza isto quando `TiersEnabled` estiver ligado, e o dono chega aqui pelo
 * mesmo caminho por onde procura as outras configurações.
 */
export function NiveisAtalho({ href = "/configuracoes/niveis" }: { href?: string }) {
    return (
        <Button size="md" color="secondary" iconLeading={Award01} href={href}>
            Níveis e Cliente+
        </Button>
    );
}
