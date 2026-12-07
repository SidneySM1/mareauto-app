import { describe, expect, it } from "vitest";
import { getRegisteredDeliverySteps, getRegisteredOsTabs } from "@/lib/os-extensions";
import { estoqueNavItems, estoqueRoutes } from "@/pages/estoque/routes";

// Contrato de rotas e menu do módulo `estoque`. O que este arquivo pega e nenhum outro pegaria:
// mudar a `key` do item de menu (o `mergeNavItems` passaria a DUPLICAR "Estoque" na sidebar em vez
// de substituir o item base), esquecer o `module` (o menu apareceria em oficina com o módulo
// desligado) ou trocar a permissão da tela de compras.
describe("pages/estoque/routes", () => {
    it("declara as duas telas de TELAS §3.19", () => {
        expect(estoqueRoutes.map((r) => r.path)).toEqual(["/estoque", "/estoque/compras"]);
        for (const rota of estoqueRoutes) expect(rota.element).toBeTruthy();
    });

    it("substitui o item de menu `estoque` da base (mesma key) no grupo Gestão", () => {
        expect(estoqueNavItems).toHaveLength(1);
        const item = estoqueNavItems[0];
        expect(item.key).toBe("estoque");
        expect(item.href).toBe("/estoque");
        expect(item.group).toBe("gestao");
        expect(item.permission).toBe("estoque.ver");
        // Sem isto o menu mostraria Estoque numa oficina com o módulo desligado.
        expect(item.module).toBe("estoque");
    });

    it("não registra aba de OS nem passo de entrega", () => {
        // A conversa com a OS é pelo pedido de peça, e a aba que o mostra é a "Execução", do módulo
        // `execucao` (dono de PartRequest). Duas abas mostrando a mesma fila divergiriam.
        expect(getRegisteredOsTabs().some((t) => t.key === "estoque")).toBe(false);
        expect(getRegisteredDeliverySteps().some((p) => p.key === "estoque")).toBe(false);
    });

    it("a aba Fornecedores não é rota: é atalho para o catálogo", () => {
        // TELAS §3.19 lista `/estoque/fornecedores`, mas a entidade `Supplier` é do catálogo
        // (CAT-06) e a tela completa está lá. Se alguém criar a rota aqui, passam a existir dois
        // cadastros de fornecedor com duas validações para divergir.
        expect(estoqueRoutes.some((r) => String(r.path).includes("fornecedores"))).toBe(false);
    });
});
