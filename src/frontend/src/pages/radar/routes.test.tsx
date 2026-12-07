// Rotas e item de menu do Radar. O defeito que este arquivo pega é SILENCIOSO: se a `key` do item
// de menu deixar de ser `radar`, `mergeNavItems` não substitui o item base da fundação — e a
// sidebar passa a mostrar DOIS Radares, um deles apontando para a rota placeholder. Nada quebra na
// compilação, e ninguém nota até abrir o menu.
//
// `module: "radar"` também é verificado: sem ele, uma oficina com o módulo desligado veria o item no
// menu e cairia numa tela que só serve para receber 403.
import { describe, expect, it } from "vitest";
import { radarNavItems, radarRoutes } from "@/pages/radar/routes";

describe("pages/radar/routes", () => {
    it("declara a rota /radar com elemento", () => {
        expect(radarRoutes.map((r) => r.path)).toEqual(["/radar"]);
        for (const rota of radarRoutes) expect(rota.element).toBeTruthy();
    });

    it("substitui o item de menu `radar` da base (mesma key) no grupo Operação", () => {
        expect(radarNavItems).toHaveLength(1);

        const item = radarNavItems[0];
        expect(item.key).toBe("radar");
        expect(item.href).toBe("/radar");
        expect(item.group).toBe("operacao");
        expect(item.permission).toBe("radar.ver");
        // Sem isto o menu mostraria Radar numa oficina com o módulo desligado.
        expect(item.module).toBe("radar");
        // Já está na barra inferior do celular (botão central): repetir no "Mais" seria ruído.
        expect(item.hideInMoreSheet).toBe(true);
        expect(item.icon).toBeTruthy();
    });

    it("não registra aba de OS nem passo de entrega", async () => {
        // O Radar vive fora da OS: ele CRIA a OS em Contato e sai de cena. Registrar uma aba aqui
        // seria sinal de que alguém confundiu o deck com um pedaço do atendimento.
        const { getRegisteredOsTabs, getRegisteredDeliverySteps } = await import("@/lib/os-extensions");

        expect(getRegisteredOsTabs().some((t) => t.key === "radar")).toBe(false);
        expect(getRegisteredDeliverySteps().some((p) => p.key === "radar")).toBe(false);
    });
});
