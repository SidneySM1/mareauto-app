// Este arquivo existe por causa da falha mais SILENCIOSA que a integração deste módulo pode ter: a
// fonte de resultados é registrada no IMPORT de `pages/busca/routes.tsx`. Se o registro sair daqui,
// a paleta abre normalmente (é da fundação) e responde "A busca global ainda não está disponível
// nesta versão" — sem erro de compilação, sem aviso no console e sem teste vermelho em outro lugar.
// Aqui fica vermelho.
//
// Importar este módulo é o que dispara o registro — é por isso que o import abaixo basta.
import { describe, expect, it } from "vitest";
import { getCommandSources } from "@/components/shared/command-palette";
import { buscaNavItems, buscaRoutes } from "@/pages/busca/routes";

describe("pages/busca/routes", () => {
    it("registra a fonte de resultados na paleta só pelo import", () => {
        const fonte = getCommandSources().find((s) => s.key === "busca");

        expect(fonte).toBeDefined();
        expect(typeof fonte!.search).toBe("function");
        // A dica substitui o texto padrão da paleta enquanto ninguém digitou nada (TELAS §2).
        expect(fonte!.hint).toContain("placa");
    });

    it("registra UMA fonte, mesmo com import duplo", () => {
        expect(getCommandSources().filter((s) => s.key === "busca")).toHaveLength(1);
    });

    it("não declara rota: a busca mora dentro da paleta (TELAS §2)", () => {
        expect(buscaRoutes).toEqual([]);
    });

    it("não declara item de menu: já está no header, na sidebar e no Ctrl K", () => {
        expect(buscaNavItems).toEqual([]);
    });
});
