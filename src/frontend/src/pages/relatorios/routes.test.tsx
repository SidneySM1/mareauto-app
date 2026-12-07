// Este arquivo existe por causa da falha mais SILENCIOSA da integração deste módulo: a rota `/`.
//
// Hoje `main.tsx` tem um placeholder "Em construção" em `/`, declarado ANTES de `MODULE_ROUTES`.
// Numa `<Routes>` do react-router a primeira correspondência ganha — então, se o integrador
// acrescentar `relatoriosRoutes` e esquecer de apagar o placeholder, a tela de abertura do sistema
// continua dizendo "Em construção" sem erro de compilação, sem aviso no console e sem nenhum outro
// teste vermelho. Aqui fica vermelho.
import { describe, expect, it } from "vitest";
import { relatoriosNavItems, relatoriosRoutes } from "@/pages/relatorios/routes";

describe("pages/relatorios/routes", () => {
    it("declara a RAIZ `/` (o Início) e `/relatorios`, nessa ordem", () => {
        expect(relatoriosRoutes.map((r) => r.path)).toEqual(["/", "/relatorios"]);
        for (const rota of relatoriosRoutes) expect(rota.element).toBeTruthy();
    });

    it("o Início NÃO tem RoleGate — `relatorios.operacional` é de todos os oito papéis", () => {
        const inicio = relatoriosRoutes.find((r) => r.path === "/");
        // Um portão aqui criaria o risco de alguém cair em /sem-acesso na tela de abertura.
        // O elemento é a página direta; quem recorta o conteúdo é o servidor, por papel.
        const nome = (inicio!.element as { type?: { name?: string } })?.type?.name;
        expect(nome).toBe("InicioPage");
    });

    it("`/relatorios` passa por RoleGate de `relatorios.gerencial`", () => {
        const relatorios = relatoriosRoutes.find((r) => r.path === "/relatorios");
        const elemento = relatorios!.element as { type?: { name?: string }; props?: { permission?: string } };

        expect(elemento.type?.name).toBe("RoleGate");
        expect(elemento.props?.permission).toBe("relatorios.gerencial");
    });

    it("substitui os itens de menu `inicio` e `relatorios` da base (mesmas keys)", () => {
        expect(relatoriosNavItems.map((i) => i.key)).toEqual(["inicio", "relatorios"]);

        const inicio = relatoriosNavItems[0];
        expect(inicio.href).toBe("/");
        expect(inicio.group).toBe("operacao");
        expect(inicio.permission).toBe("relatorios.operacional");
        // O Início já é o primeiro item da barra inferior; repetir no "Mais" é ruído.
        expect(inicio.hideInMoreSheet).toBe(true);

        const relatorios = relatoriosNavItems[1];
        expect(relatorios.href).toBe("/relatorios");
        expect(relatorios.group).toBe("gestao");
        expect(relatorios.permission).toBe("relatorios.gerencial");
        // Relatórios NÃO tem flag de módulo: existe em toda oficina (REQUISITOS §1).
        expect(relatorios.module).toBeUndefined();
    });
});
