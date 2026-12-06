// Entrada do front do Maré Auto. Providers: QueryClient → Theme → I18n pt-BR → BrowserRouter →
// RouteProvider (react-aria navega pelo router) → AuthProvider → Toaster → rotas.
import type { ReactNode } from "react";
import { QueryClientProvider } from "@tanstack/react-query";
import { I18nProvider } from "react-aria";
import { createRoot } from "react-dom/client";
import { BrowserRouter, Route, type RouteObject, Routes } from "react-router";
import { Toaster } from "@/components/application/notifications/toaster";
import { type AccessRule, RoleGate } from "@/components/shared/role-gate";
import AppLayout from "@/layouts/app-layout";
import { AuthProvider } from "@/lib/auth";
import { queryClient } from "@/lib/query";
import { auditoriaRoutes } from "@/pages/auditoria/routes";
import ConvitePage from "@/pages/auth/convite";
import LoginPage from "@/pages/auth/login";
import RecuperarSenhaPage from "@/pages/auth/recuperar-senha";
import RedefinirSenhaPage from "@/pages/auth/redefinir-senha";
import { catalogoRoutes } from "@/pages/catalogo/routes";
import { clientesPublicRoutes, clientesRoutes } from "@/pages/clientes/routes";
import { equipeRoutes } from "@/pages/equipe/routes";
import { integracoesRoutes } from "@/pages/integracoes/routes";
import { manutencaoRoutes } from "@/pages/manutencao/routes";
import { mensagensRoutes } from "@/pages/mensagens/routes";
import NaoEncontradoPage from "@/pages/nao-encontrado";
import PlaceholderPage, { PublicPlaceholderPage } from "@/pages/placeholder";
import SemAcessoPage from "@/pages/sem-acesso";
import { veiculosRoutes } from "@/pages/veiculos/routes";
import { RouteProvider } from "@/providers/router-provider";
import { ThemeProvider } from "@/providers/theme-provider";
import "@/styles/globals.css";

/** Elemento protegido por permissão/flag/papel (RoleGate → /sem-acesso). */
const gate = (element: ReactNode, rule: AccessRule) => <RoleGate {...rule}>{element}</RoleGate>;
const ph = (title: string, description?: string) => <PlaceholderPage title={title} description={description} />;

// Pátio: Mecânico/Auxiliar (os.ver p), Recepção em leitura, Gerente e Dono (TELAS §1.1)
const PATIO_ROLES: AccessRule["roles"] = ["Owner", "Manager", "Receptionist", "Mechanic", "MechanicAssistant"];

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
];

// Públicas dos módulos: ficam FORA do AppLayout (sem sessão, sem menu).
const MODULE_PUBLIC_ROUTES: RouteObject[] = [...clientesPublicRoutes];

createRoot(document.getElementById("root")!).render(
    <QueryClientProvider client={queryClient}>
        <ThemeProvider>
            {/* Strings padrão do react-aria em pt-BR. */}
            <I18nProvider locale="pt-BR">
                <BrowserRouter>
                    <RouteProvider>
                        <AuthProvider>
                            <Toaster />
                            <Routes>
                                {/* Autenticação (sem sessão) */}
                                <Route path="/login" element={<LoginPage />} />
                                <Route path="/convite/:token" element={<ConvitePage />} />
                                <Route path="/recuperar-senha" element={<RecuperarSenhaPage />} />
                                <Route path="/redefinir-senha/:token" element={<RedefinirSenhaPage />} />

                                {/* Públicas (/p/*, TELAS §3.32) — placeholders até os módulos os/orcamento/pesquisa/clientes entregarem */}
                                <Route path="/p/os/:token" element={<PublicPlaceholderPage title="Acompanhamento do serviço" />} />
                                <Route path="/p/os/:token/orcamento" element={<PublicPlaceholderPage title="Aprovação do orçamento" />} />
                                <Route path="/p/os/:token/imprimir" element={<PublicPlaceholderPage title="Impressão da ordem de serviço" />} />
                                <Route path="/p/pesquisa/:token" element={<PublicPlaceholderPage title="Pesquisa de satisfação" />} />
                                {renderRouteObjects(MODULE_PUBLIC_ROUTES)}

                                {/* App (com sessão) */}
                                <Route element={<AppLayout />}>
                                    {/* ── MÓDULOS: início dos placeholders (TELAS §3) ── */}
                                    <Route path="/" element={ph("Início", "Painel da oficina por papel.")} />
                                    <Route path="/patio" element={gate(ph("Pátio"), { roles: PATIO_ROLES })} />
                                    <Route path="/os" element={gate(ph("Ordens de serviço"), { permission: "os.ver" })} />
                                    <Route path="/os/nova" element={gate(ph("Nova entrada"), { permission: "os.criar" })} />
                                    <Route path="/os/:id" element={gate(ph("Detalhe da OS"), { permission: "os.ver" })} />
                                    <Route path="/os/:id/orcamento" element={gate(ph("Orçamento"), { permission: "os.ver" })} />
                                    <Route path="/os/:id/checkin" element={gate(ph("Completar check-in"), { permission: "os.checkin" })} />
                                    <Route path="/os/:id/entrega" element={gate(ph("Entrega"), { permission: "os.entregar" })} />
                                    <Route path="/os/:id/imprimir" element={gate(ph("Impressão"), { permission: "os.ver" })} />
                                    <Route path="/radar" element={gate(ph("Radar"), { permission: "radar.ver", module: "radar" })} />
                                    <Route path="/agenda" element={gate(ph("Agenda"), { permission: "agenda.ver" })} />
                                    {/* clientes, veiculos e catalogo: rotas reais em MODULE_ROUTES */}
                                    <Route path="/estoque" element={gate(ph("Estoque"), { permission: "estoque.ver", module: "estoque" })} />
                                    <Route path="/estoque/compras" element={gate(ph("Compras"), { permission: "estoque.comprar", module: "estoque" })} />
                                    <Route path="/estoque/fornecedores" element={gate(ph("Fornecedores"), { permission: "estoque.ver", module: "estoque" })} />
                                    <Route path="/financeiro" element={gate(ph("Financeiro"), { permission: "financeiro.ver", module: "financeiro" })} />
                                    <Route path="/financeiro/receber" element={gate(ph("A receber"), { permission: "financeiro.ver", module: "financeiro" })} />
                                    <Route
                                        path="/financeiro/comissoes"
                                        element={gate(ph("Comissões"), { permission: "financeiro.comissoes", module: "financeiro" })}
                                    />
                                    <Route path="/garantias" element={gate(ph("Garantias"), { permission: "garantia.ver" })} />
                                    <Route path="/lembretes" element={gate(ph("Lembretes"), { permission: "lembretes.ver" })} />
                                    <Route path="/pesquisas" element={gate(ph("Satisfação"), { permission: "pesquisa.ver", module: "pesquisa" })} />
                                    <Route path="/relatorios" element={gate(ph("Relatórios"), { permission: "relatorios.gerencial" })} />
                                    {/* equipe, perfil, mensagens, notificacoes, integracoes e auditoria: rotas reais em MODULE_ROUTES */}
                                    <Route path="/configuracoes" element={gate(ph("Configurações"), { permission: "configuracoes.editar" })} />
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
