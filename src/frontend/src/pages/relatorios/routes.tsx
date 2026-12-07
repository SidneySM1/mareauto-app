// Rotas e itens de menu do módulo `relatorios` (PLANO §3; §3.19). O integrador importa daqui em
// `main.tsx`: `relatoriosRoutes` entra dentro do <AppLayout /> e `relatoriosNavItems` no
// `mergeNavItems`.
//
// ⚠️ ATENÇÃO DO INTEGRADOR: a primeira rota deste array é a RAIZ (`/`), o Início. Hoje `main.tsx`
// tem `<Route path="/" element={ph("Início", …)} />` entre os placeholders — essa linha sai, e
// `relatoriosRoutes` entra. Se as duas ficarem, a que estiver declarada primeiro ganha e a tela
// continua "Em construção".
//
// O Início NÃO leva `RoleGate`: `relatorios.operacional` é "✓" para os oito papéis (REQUISITOS §3)
// e um portão aqui só criaria o risco de alguém cair em `/sem-acesso` na tela de abertura do
// sistema. Quem recorta o conteúdo é o servidor, por papel. `/relatorios` leva portão de
// `relatorios.gerencial`, e o recorte fino (Comercial só Radar, Financeiro só dinheiro) vem de
// `GET /api/relatorios/disponiveis`.
import { Suspense, lazy } from "react";
import type { RouteObject } from "react-router";
import { BarChart01, HomeLine } from "@untitledui/icons";
import type { NavItem } from "@/components/features/navigation/nav-items";
import { RoleGate } from "@/components/shared/role-gate";
import { SkeletonCard } from "@/components/shared/skeleton-card";
import InicioPage from "@/pages/inicio/index";

/**
 * Relatórios entra por `lazy` e o Início NÃO.
 *
 * O Início é a rota `/`, a primeira coisa que carrega depois do login, e NF-01 pede primeira
 * interação em menos de 1 s no 4G — então ele é importado direto. Relatórios carrega o recharts
 * (~100 KB gzip) para quatro papéis, num clique que ninguém dá nos primeiros segundos: pôr isso no
 * pacote inicial cobraria do celular do mecânico um gráfico que ele nem pode ver.
 *
 * O `Suspense` fica AQUI, dentro do elemento da rota, e não em `main.tsx`: o fallback é deste
 * módulo, e o integrador não precisa saber que esta rota é preguiçosa.
 */
const RelatoriosPage = lazy(() => import("@/pages/relatorios/index"));

export const relatoriosRoutes: RouteObject[] = [
    { path: "/", element: <InicioPage /> },
    {
        path: "/relatorios",
        element: (
            <RoleGate permission="relatorios.gerencial">
                <Suspense
                    fallback={
                        <div className="grid gap-4 px-4 py-6 lg:grid-cols-2 lg:px-8">
                            <SkeletonCard lines={4} />
                            <SkeletonCard lines={4} />
                        </div>
                    }
                >
                    <RelatoriosPage />
                </Suspense>
            </RoleGate>
        ),
    },
];

/**
 * Mesmas `key`s dos itens base da fundação (`inicio` e `relatorios`), então `mergeNavItems`
 * substitui em vez de acrescentar. As permissões são as mesmas do item base de propósito: trocar
 * uma delas aqui mudaria o menu sem mudar a rota.
 */
export const relatoriosNavItems: NavItem[] = [
    {
        key: "inicio",
        label: "Início",
        href: "/",
        icon: HomeLine,
        group: "operacao",
        permission: "relatorios.operacional",
        hideInMoreSheet: true,
    },
    {
        key: "relatorios",
        label: "Relatórios",
        href: "/relatorios",
        icon: BarChart01,
        group: "gestao",
        permission: "relatorios.gerencial",
    },
];
