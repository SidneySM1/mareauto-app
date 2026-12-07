// Entrada do front do Maré Auto. Providers: QueryClient → Theme → I18n pt-BR → BrowserRouter →
// RouteProvider (react-aria navega pelo router) → AuthProvider → Toaster → rotas.
import type { ReactNode } from "react";
import { QueryClientProvider } from "@tanstack/react-query";
import { I18nProvider } from "react-aria";
import { createRoot } from "react-dom/client";
import { BrowserRouter, Navigate, Route, type RouteObject, Routes } from "react-router";
import { Toaster } from "@/components/application/notifications/toaster";
import { PwaInstall } from "@/components/shared/pwa-install";
import { PwaUpdateToast } from "@/components/shared/pwa-update-toast";
import AppLayout from "@/layouts/app-layout";
import { AuthProvider } from "@/lib/auth";
import { registrarServiceWorker } from "@/lib/pwa";
import { queryClient } from "@/lib/query";
import { agendaPublicRoutes, agendaRoutes } from "@/pages/agenda/routes";
import { auditoriaRoutes } from "@/pages/auditoria/routes";
import ConvitePage from "@/pages/auth/convite";
import LoginPage from "@/pages/auth/login";
import RecuperarSenhaPage from "@/pages/auth/recuperar-senha";
import RedefinirSenhaPage from "@/pages/auth/redefinir-senha";
import { buscaRoutes } from "@/pages/busca/routes";
import { catalogoRoutes } from "@/pages/catalogo/routes";
import { clientesPublicRoutes, clientesRoutes } from "@/pages/clientes/routes";
import { configuracoesRoutes } from "@/pages/configuracoes/routes";
import { equipeRoutes } from "@/pages/equipe/routes";
import { estoqueRoutes } from "@/pages/estoque/routes";
import { financeiroRoutes } from "@/pages/financeiro/routes";
import { garantiaRoutes } from "@/pages/garantias/routes";
import { integracoesRoutes } from "@/pages/integracoes/routes";
import { lembretesRoutes } from "@/pages/lembretes/routes";
import { manutencaoRoutes } from "@/pages/manutencao/routes";
import { mensagensRoutes } from "@/pages/mensagens/routes";
import NaoEncontradoPage from "@/pages/nao-encontrado";
import { niveisRoutes } from "@/pages/niveis/routes";
import { orcamentoPublicRoutes, orcamentoRoutes } from "@/pages/orcamento/routes";
import { osPublicRoutes, osRoutes } from "@/pages/os/routes";
import { execucaoRoutes } from "@/pages/patio/routes";
import { pesquisaPublicRoutes, pesquisaRoutes } from "@/pages/pesquisas/routes";
import { radarRoutes } from "@/pages/radar/routes";
import { tecnicoRoutes } from "@/pages/tecnico/routes";
import { relatoriosRoutes } from "@/pages/relatorios/routes";
import SemAcessoPage from "@/pages/sem-acesso";
import { veiculosRoutes } from "@/pages/veiculos/routes";
import { RouteProvider } from "@/providers/router-provider";
import { ThemeProvider } from "@/providers/theme-provider";
import "@/styles/globals.css";

// NÃO EXISTE MAIS `gate` NEM `ph` AQUI, e isso é proposital: com os 21 módulos entregues, toda
// rota é real. Cada módulo já traz o próprio RoleGate dentro do seu routes.tsx, que é onde a regra
// de acesso fica perto da tela que ela protege. As telas "Em construção" moravam aqui e venciam a
// rota real por virem antes na lista — foi assim que /, /patio, /garantias, /configuracoes e as três
// de estoque continuaram em branco depois de prontas, sem erro nenhum.

/** Converte `RouteObject[]` (exportados pelos módulos em `pages/<modulo>/routes.tsx`) em `<Route>`s. */
function renderRouteObjects(routes: RouteObject[]): ReactNode {
    return routes.map((route, index) =>
        route.index ? (
            <Route key={`index-${index}`} index element={route.element} />
        ) : (
            <Route key={route.path ?? index} path={route.path} element={route.element}>
                {route.children ? renderRouteObjects(route.children) : null}
            </Route>
        ),
    );
}

// MÓDULOS: o integrador substitui os placeholders pelas rotas de pages/<modulo>/routes.tsx.
// Cada módulo exporta `export const <modulo>Routes: RouteObject[]` (já com RoleGate quando precisar) e
// `export const <modulo>NavItems`; importar o routes.tsx também registra as abas/passos em os-extensions.ts.
// Ex.: `import { clientesRoutes } from "@/pages/clientes/routes";` e `MODULE_ROUTES.push(...clientesRoutes)`.
//
// Cada módulo declara as próprias rotas no seu routes.tsx; aqui elas só são somadas, na ordem em que
// os módulos entraram. Importar o routes.tsx também é o que executa os registros de aba da OS e de
// passo da entrega (ver lib/os-extensions.ts), por isso o import não pode ser condicional.
const MODULE_ROUTES: RouteObject[] = [
    ...clientesRoutes,
    ...veiculosRoutes,
    ...catalogoRoutes,
    ...equipeRoutes,
    ...mensagensRoutes,
    ...integracoesRoutes,
    ...auditoriaRoutes,
    ...manutencaoRoutes,
    ...osRoutes,
    ...agendaRoutes,
    ...pesquisaRoutes,
    ...orcamentoRoutes,
    ...execucaoRoutes,
    ...garantiaRoutes,
    ...financeiroRoutes,
    ...lembretesRoutes,
    // `buscaRoutes` é [] de propósito: a busca vive dentro da paleta de comandos. O IMPORT é o
    // que registra a fonte de resultados (registerCommandSource), então não remova por parecer
    // inútil — `pages/busca/routes.test.tsx` trava exatamente isso.
    ...buscaRoutes,
    ...configuracoesRoutes,
    ...relatoriosRoutes,
    ...estoqueRoutes,
    ...radarRoutes,
    ...niveisRoutes,
    ...tecnicoRoutes,
];

// Públicas dos módulos: ficam FORA do AppLayout (sem sessão, sem menu).
const MODULE_PUBLIC_ROUTES: RouteObject[] = [
    ...clientesPublicRoutes,
    ...osPublicRoutes,
    ...pesquisaPublicRoutes,
    ...orcamentoPublicRoutes,
    ...agendaPublicRoutes,
];

// PWA (PLANO §2, Onda 2): registra /sw.js. Só roda em produção e em contexto seguro — a própria
// função decide e não faz nada em `vite dev`. Fora do React de propósito: é uma vez por aba.
registrarServiceWorker();

createRoot(document.getElementById("root")!).render(
    <QueryClientProvider client={queryClient}>
        <ThemeProvider>
            {/* Strings padrão do react-aria em pt-BR. */}
            <I18nProvider locale="pt-BR">
                <BrowserRouter>
                    <RouteProvider>
                        <AuthProvider>
                            <Toaster />
                            {/* PWA: o aviso de versão nova é só um ouvinte (abre um toast, por isso
                                vem depois do Toaster); o convite de instalação é a faixa do rodapé. */}
                            <PwaUpdateToast />
                            <PwaInstall />
                            <Routes>
                                {/* Autenticação (sem sessão) */}
                                <Route path="/login" element={<LoginPage />} />
                                <Route path="/convite/:token" element={<ConvitePage />} />
                                <Route path="/recuperar-senha" element={<RecuperarSenhaPage />} />
                                <Route path="/redefinir-senha/:token" element={<RedefinirSenhaPage />} />

                                {/* Públicas (/p/*, TELAS §3.32) — todas reais; placeholders de os/orcamento/pesquisa/clientes já saíram */}
                                {renderRouteObjects(MODULE_PUBLIC_ROUTES)}

                                {/* App (com sessão) */}
                                <Route element={<AppLayout />}>
                                    {/* ── MÓDULOS: início dos placeholders (TELAS §3) ── */}
                                    {/* os, orcamento e execucao (pátio): rotas reais em MODULE_ROUTES */}{" "}
                                    {/* clientes, veiculos e catalogo: rotas reais em MODULE_ROUTES */}{" "}
                                    {/* A aba Fornecedores do estoque é ATALHO (TELAS §3.19): a tela
                                        completa é do catálogo (CAT-06). Redirecionar em vez de deixar
                                        o placeholder evita uma terceira tela de fornecedor, vazia. */}
                                    <Route path="/estoque/fornecedores" element={<Navigate to="/catalogo?aba=fornecedores" replace />} />
                                    {/* garantias, financeiro e lembretes: rotas reais em MODULE_ROUTES */}
                                    {/* equipe, perfil, mensagens, notificacoes, integracoes e auditoria: rotas reais em MODULE_ROUTES */}
                                    {/* ── MÓDULOS: fim dos placeholders ── */}
                                    {renderRouteObjects(MODULE_ROUTES)}
                                    <Route path="/sem-acesso" element={<SemAcessoPage />} />
                                    <Route path="*" element={<NaoEncontradoPage />} />
                                </Route>
                            </Routes>
                        </AuthProvider>
                    </RouteProvider>
                </BrowserRouter>
            </I18nProvider>
        </ThemeProvider>
    </QueryClientProvider>,
);
