// Rotas do módulo `orcamento` (PLANO §3). O integrador importa daqui em `main.tsx`:
//   MODULE_ROUTES.push(...orcamentoRoutes)              → dentro do <AppLayout />
//   MODULE_PUBLIC_ROUTES.push(...orcamentoPublicRoutes) → FORA do AppLayout (sem sessão)
//
// O módulo NÃO tem item de menu: o orçamento vive dentro da OS (não existe orçamento sem OS), então
// não há `orcamentoNavItems` — nada a mesclar em `nav-items.ts`.
//
// IMPORTA: o `registerOsTab` abaixo roda no IMPORT deste arquivo. É assim que a aba "Orçamento"
// aparece em `/os/:id` sem o módulo `os` conhecer este módulo (PLANO §3.23). Se o integrador
// esquecer de importar as rotas em `main.tsx`, a aba simplesmente não aparece — e nada quebra.
import type { RouteObject } from "react-router";
import { RoleGate } from "@/components/shared/role-gate";
import { registerOsTab } from "@/lib/os-extensions";
import OrcamentoPage from "@/pages/orcamento/orcamento";
import { QuoteTab } from "@/pages/orcamento/quote-tab";
import PublicOsOrcamentoPage from "@/pages/public/os-orcamento";

/** Aba do detalhe da OS: Resumo 10 · **Orçamento 20** · Execução 30 (ordens de `os-extensions.ts`). */
registerOsTab({
    key: "orcamento",
    label: "Orçamento",
    element: <QuoteTab />,
    permission: "os.ver",
    order: 20,
});

/** Rotas internas (com sessão e AppLayout), já com o RoleGate da sua permissão. */
export const orcamentoRoutes: RouteObject[] = [
    {
        path: "/os/:id/orcamento",
        element: (
            <RoleGate permission="os.ver">
                <OrcamentoPage />
            </RoleGate>
        ),
    },
];

/**
 * Rota pública (TELAS §3.32): sem sessão, FORA do <AppLayout />. É o link que vai no WhatsApp do
 * cliente para ele aprovar item por item.
 */
export const orcamentoPublicRoutes: RouteObject[] = [
    { path: "/p/os/:token/orcamento", element: <PublicOsOrcamentoPage /> },
];
