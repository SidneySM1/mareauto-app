// Rotas, item de menu, aba da OS e passo da entrega do módulo `financeiro` (PLANO §3.17; §3.23).
//
// O integrador importa daqui em `main.tsx`:
//   MODULE_ROUTES.push(...financeiroRoutes)        → dentro do <AppLayout />
//   mergeNavItems(..., financeiroNavItems)         → menu (o item base já existe com a mesma key)
//
// ⚠️ OS DOIS REGISTROS ABAIXO RODAM NO **IMPORT** DESTE ARQUIVO. É assim que a aba "Financeiro"
// aparece em `/os/:id` e o passo "Pagamento" aparece em `/os/:id/entrega` sem o módulo `os` conhecer
// este módulo. Se o integrador esquecer de importar as rotas em `main.tsx`:
//   · a aba e o passo simplesmente NÃO aparecem;
//   · a tela de entrega volta ao toggle informativo "Pagamento recebido" (comportamento atual, que
//     continua correto com o módulo desligado);
//   · NADA acusa erro — nem no console, nem no build, nem em teste.
// É a armadilha mais silenciosa da integração: importar `financeiroRoutes` é o que liga o módulo.
import { BankNote01 } from "@untitledui/icons";
import type { RouteObject } from "react-router";
import { FinanceTab } from "@/components/features/financeiro/finance-tab";
import { PaymentStep } from "@/components/features/financeiro/payment-step";
import type { NavItem } from "@/components/features/navigation/nav-items";
import { RoleGate } from "@/components/shared/role-gate";
import { registerDeliveryStep, registerOsTab } from "@/lib/os-extensions";
import ComissoesPage from "@/pages/financeiro/comissoes";
import FinanceiroPage from "@/pages/financeiro/index";
import ReceberPage from "@/pages/financeiro/receber";

/**
 * Aba Financeiro do detalhe da OS — key e ordem FIXAS (`financeiro`, 70), o contrato que o módulo
 * `os` já espera (PLANO §3.23). `module: "financeiro"` faz `useOsTabs()` esconder a aba quando a
 * flag está desligada, sem este módulo precisar checar nada.
 */
registerOsTab({
    key: "financeiro",
    label: "Financeiro",
    element: <FinanceTab />,
    permission: ["financeiro.ver", "os.entregar"],
    module: "financeiro",
    order: 70,
});

/**
 * Passo Pagamento da entrega — key e ordem FIXAS (`pagamento`, 20): `pages/os/entrega.tsx` monta
 * Conferência (10) → passos registrados → Termo (30) e filtra por `order > 10 && order < 30`.
 *
 * `optional: true` porque a entrega pode seguir com "Pagar depois" autorizado (RN-26): o passo é
 * obrigatório como ETAPA, não como pagamento à vista.
 */
registerDeliveryStep({
    key: "pagamento",
    label: "Pagamento",
    element: <PaymentStep />,
    permission: ["financeiro.receber", "os.entregar"],
    module: "financeiro",
    order: 20,
    optional: true,
});

/**
 * Rotas internas (com sessão e AppLayout), já com o RoleGate da permissão.
 *
 * As três telas exigem `financeiro.ver` — exceto Comissões, que o MECÂNICO abre para ver as suas
 * (REQUISITOS §3, marcador `p` em `financeiro.comissoes`); o recorte "só as próprias" é feito no
 * servidor, não escondido aqui.
 */
export const financeiroRoutes: RouteObject[] = [
    {
        path: "/financeiro",
        element: (
            <RoleGate permission="financeiro.ver" module="financeiro">
                <FinanceiroPage />
            </RoleGate>
        ),
    },
    {
        path: "/financeiro/receber",
        element: (
            <RoleGate permission="financeiro.ver" module="financeiro">
                <ReceberPage />
            </RoleGate>
        ),
    },
    {
        path: "/financeiro/comissoes",
        element: (
            <RoleGate permission="financeiro.comissoes" module="financeiro">
                <ComissoesPage />
            </RoleGate>
        ),
    },
];

/** Mesma `key` do item base da fundação (`financeiro`), então `mergeNavItems` substitui. */
export const financeiroNavItems: NavItem[] = [
    {
        key: "financeiro",
        label: "Financeiro",
        href: "/financeiro",
        icon: BankNote01,
        group: "gestao",
        permission: "financeiro.ver",
        module: "financeiro",
    },
];
