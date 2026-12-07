import { describe, expect, it } from "vitest";
import { getRegisteredOsTabs } from "@/lib/os-extensions";
import { execucaoNavItems, execucaoRoutes } from "@/pages/patio/routes";

// O módulo `os` JÁ espera a aba com a chave "execucao" e ordem 30 (PLANO §3.8/§3.23): mudar qualquer
// uma das duas faz a aba desaparecer do detalhe da OS sem erro de compilação nenhum. Este teste é o
// que denuncia isso.
describe("pages/patio/routes", () => {
    it("registra a aba Execução com a chave e a ordem que o módulo `os` espera", () => {
        const aba = getRegisteredOsTabs().find((t) => t.key === "execucao");
        expect(aba).toBeDefined();
        expect(aba!.label).toBe("Execução");
        expect(aba!.order).toBe(30);
        expect(aba!.element).toBeTruthy();
        // Quem vê a OS vê a aba; as ações dentro dela refinam a permissão.
        expect(aba!.permission).toBe("os.ver");
    });

    it("declara /patio e a fila de pedidos de peça", () => {
        expect(execucaoRoutes.map((r) => r.path)).toEqual(["/patio", "/patio/pedidos"]);
        for (const rota of execucaoRoutes) expect(rota.element).toBeTruthy();
    });

    it("substitui o item de menu `patio` da base (mesma key) no grupo Operação", () => {
        expect(execucaoNavItems).toHaveLength(1);
        const item = execucaoNavItems[0];
        expect(item.key).toBe("patio");
        expect(item.href).toBe("/patio");
        expect(item.group).toBe("operacao");
        expect(item.roles).toContain("Mechanic");
        expect(item.roles).toContain("Receptionist");
    });
});
