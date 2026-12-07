// Rotas e item de menu do módulo `estoque` (PLANO §3.16; TELAS §3.19).
//
// O integrador importa daqui em `main.tsx`:
//   MODULE_ROUTES.push(...estoqueRoutes)      → dentro do <AppLayout />
//   mergeNavItems(..., estoqueNavItems)       → menu (o item base já existe com a mesma key)
//
// NENHUMA ABA DE OS É REGISTRADA por este módulo, de propósito. A conversa do estoque com a ordem de
// serviço acontece pelo PEDIDO DE PEÇA, e a aba que o mostra dentro da OS já é a "Execução", do
// módulo `execucao` (que é o dono de `PartRequest`). Registrar uma aba "Estoque" em `/os/:id` daria
// dois lugares mostrando a mesma fila, com dois contratos para divergir.
//
// A aba Fornecedores de TELAS §3.19 também não tem rota aqui: é ATALHO para
// `/catalogo?aba=fornecedores`. A entidade `Supplier` é do catálogo (CAT-06) e a tela completa está
// lá; a rota `/estoque/fornecedores` não existe no front por isso.
import type { RouteObject } from "react-router";
import { Package } from "@untitledui/icons";
import type { NavItem } from "@/components/features/navigation/nav-items";
import { RoleGate } from "@/components/shared/role-gate";
import ComprasPage from "@/pages/estoque/compras";
import EstoquePage from "@/pages/estoque/index";

/**
 * As duas telas internas, já com o `RoleGate` da permissão E da flag de módulo.
 *
 * `module: "estoque"` no RoleGate é o que faz a rota mostrar "Sem acesso" em vez de disparar um
 * `403 modulo_desligado` atrás do outro quando o módulo está desligado: o servidor recusaria todas
 * as chamadas, e a tela mostraria quatro estados de erro sem dizer o motivo real.
 *
 * `/estoque` exige `estoque.ver`; `/estoque/compras` exige `estoque.comprar` — na matriz
 * (REQUISITOS §3) as duas são de Dono, Gerente e Estoquista, e a Recepção tem `estoque.ver` para
 * consultar saldo no balcão sem poder comprar.
 */
export const estoqueRoutes: RouteObject[] = [
    {
        path: "/estoque",
        element: (
            <RoleGate permission="estoque.ver" module="estoque">
                <EstoquePage />
            </RoleGate>
        ),
    },
    {
        path: "/estoque/compras",
        element: (
            <RoleGate permission="estoque.comprar" module="estoque">
                <ComprasPage />
            </RoleGate>
        ),
    },
];

/** Mesma `key` do item base da fundação (`estoque`), então `mergeNavItems` substitui. */
export const estoqueNavItems: NavItem[] = [
    {
        key: "estoque",
        label: "Estoque",
        href: "/estoque",
        icon: Package,
        group: "gestao",
        permission: "estoque.ver",
        module: "estoque",
    },
];
