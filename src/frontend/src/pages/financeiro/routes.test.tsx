import { describe, expect, it } from "vitest";
import { getRegisteredDeliverySteps, getRegisteredOsTabs } from "@/lib/os-extensions";
import { financeiroNavItems, financeiroRoutes } from "@/pages/financeiro/routes";

// Este arquivo existe por causa da falha mais SILENCIOSA da integração: a aba e o passo são
// registrados no IMPORT de `pages/financeiro/routes.tsx`, com chave e ordem que o módulo `os` já
// espera (PLANO §3.17/§3.23). Mudar a chave, a ordem ou esquecer o registro faz a aba e o passo
// desaparecerem de `/os/:id` e de `/os/:id/entrega` sem erro de compilação, sem aviso no console e
// sem teste vermelho em nenhum outro lugar. Aqui fica vermelho.
//
// Importar este módulo é o que dispara os dois registros — é por isso que o import acima basta.
describe("pages/financeiro/routes", () => {
    it("registra a aba Financeiro com a chave, a ordem e a flag que o módulo `os` espera", () => {
        const aba = getRegisteredOsTabs().find((t) => t.key === "financeiro");
        expect(aba).toBeDefined();
        expect(aba!.label).toBe("Financeiro");
        expect(aba!.order).toBe(70);
        expect(aba!.element).toBeTruthy();
        // `module` é o que faz `useOsTabs()` esconder a aba com a flag desligada.
        expect(aba!.module).toBe("financeiro");
        // A Recepção abre a aba com `os.entregar`, sem ter o painel financeiro (API §18).
        expect(aba!.permission).toEqual(["financeiro.ver", "os.entregar"]);
    });

    it("registra o passo Pagamento na faixa que a tela de entrega renderiza", () => {
        const passo = getRegisteredDeliverySteps().find((p) => p.key === "pagamento");
        expect(passo).toBeDefined();
        expect(passo!.label).toBe("Pagamento");
        // `pages/os/entrega.tsx` filtra por `order > 10 && order < 30`: fora disso o passo não aparece.
        expect(passo!.order).toBe(20);
        expect(passo!.order).toBeGreaterThan(10);
        expect(passo!.order).toBeLessThan(30);
        expect(passo!.module).toBe("financeiro");
        // Opcional como ETAPA: a entrega pode seguir com "Pagar depois" autorizado (RN-26).
        expect(passo!.optional).toBe(true);
        expect(passo!.element).toBeTruthy();
    });

    it("declara as três telas de TELAS §3.20", () => {
        expect(financeiroRoutes.map((r) => r.path)).toEqual(["/financeiro", "/financeiro/receber", "/financeiro/comissoes"]);
        for (const rota of financeiroRoutes) expect(rota.element).toBeTruthy();
    });

    it("substitui o item de menu `financeiro` da base (mesma key) no grupo Gestão", () => {
        expect(financeiroNavItems).toHaveLength(1);
        const item = financeiroNavItems[0];
        expect(item.key).toBe("financeiro");
        expect(item.href).toBe("/financeiro");
        expect(item.group).toBe("gestao");
        expect(item.permission).toBe("financeiro.ver");
        // Sem isto o menu mostraria Financeiro numa oficina com o módulo desligado.
        expect(item.module).toBe("financeiro");
    });
});
