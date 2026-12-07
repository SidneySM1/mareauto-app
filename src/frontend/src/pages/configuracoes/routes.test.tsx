// O que o integrador consome deste módulo: `configuracoesRoutes` e `configuracoesNavItems`.
//
// Este arquivo trava as duas decisões que outra tela JÁ DEPENDE e que não dariam erro de
// compilação se mudassem:
//  - a rota é `/configuracoes` com a aba na QUERY, porque `features/manutencao/plan-table.tsx`
//    manda para `/configuracoes?aba=manutencao` e o deep link de `radar.rule_review` usa o mesmo
//    formato. Virar `/configuracoes/manutencao` quebraria os dois em silêncio;
//  - a `key` do item de menu é `configuracoes`, a mesma da lista base da fundação, para o
//    `mergeNavItems` SUBSTITUIR o item em vez de duplicar "Configurações" na sidebar.
import { describe, expect, it } from "vitest";
import { BASE_NAV_ITEMS, filterNavItems, mergeNavItems } from "@/components/features/navigation/nav-items";
import { configuracoesNavItems, configuracoesRoutes } from "@/pages/configuracoes/routes";

describe("pages/configuracoes/routes", () => {
    it("declara uma rota só, em /configuracoes", () => {
        expect(configuracoesRoutes.map((r) => r.path)).toEqual(["/configuracoes"]);
        expect(configuracoesRoutes[0].element).toBeTruthy();
        // Sem rotas filhas: a aba vive em `?aba=`.
        expect(configuracoesRoutes[0].children).toBeUndefined();
    });

    it("o item de menu substitui o da base em vez de duplicar", () => {
        const base = BASE_NAV_ITEMS.filter((i) => i.key === "configuracoes");
        expect(base).toHaveLength(1);

        const fundido = mergeNavItems(BASE_NAV_ITEMS, configuracoesNavItems);
        expect(fundido.filter((i) => i.key === "configuracoes")).toHaveLength(1);
    });

    it("fica no grupo Administração com a permissão de Dono e Gerente", () => {
        expect(configuracoesNavItems).toHaveLength(1);
        const item = configuracoesNavItems[0];
        expect(item.key).toBe("configuracoes");
        expect(item.href).toBe("/configuracoes");
        expect(item.group).toBe("administracao");
        expect(item.permission).toBe("configuracoes.editar");
        // Não é módulo opcional: a tela existe sempre (REQUISITOS §1).
        expect(item.module).toBeUndefined();
    });

    it("some do menu de quem não tem a permissão", () => {
        const fundido = mergeNavItems(BASE_NAV_ITEMS, configuracoesNavItems);
        const acesso = (can: (c: string) => boolean) => ({
            role: null,
            can: (chave: unknown) => can(String(chave)),
            isModuleEnabled: () => true,
        });

        const comPermissao = filterNavItems(fundido, acesso(() => true));
        expect(comPermissao.some((i) => i.key === "configuracoes")).toBe(true);

        const semPermissao = filterNavItems(fundido, acesso((c) => c !== "configuracoes.editar"));
        expect(semPermissao.some((i) => i.key === "configuracoes")).toBe(false);
    });

    it("não força `order`, para continuar entre Integrações e Auditoria", () => {
        // Um `order` aqui jogaria Configurações para cima de Equipe no grupo Administração.
        expect(configuracoesNavItems[0].order).toBeUndefined();

        const administracao = mergeNavItems(BASE_NAV_ITEMS, configuracoesNavItems)
            .filter((i) => i.group === "administracao")
            .map((i) => i.key);
        expect(administracao.indexOf("configuracoes")).toBeGreaterThan(administracao.indexOf("equipe"));
        expect(administracao.indexOf("configuracoes")).toBeLessThan(administracao.indexOf("auditoria"));
    });
});
