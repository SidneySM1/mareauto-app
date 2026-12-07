// A DECISÃO dos metadados (a escrita no DOM é separada justamente para isto: a suíte roda em Node,
// sem DOM, e não vale acrescentar `jsdom` ao build por seis linhas de atribuição).
//
// O que está travado aqui é o que o usuário percebe: o título da aba identifica a tela, e página
// pública declara `noindex` — uma OS de cliente indexada no Google é dado exposto para sempre, e o
// token no resultado de busca é o acesso junto.
import { describe, expect, it } from "vitest";
import { SUFIXO_DA_ABA, planoDeMetadados } from "./metadados";

describe("planoDeMetadados", () => {
    it("põe o nome da tela antes do nome do sistema", () => {
        expect(planoDeMetadados({ titulo: "Nova entrada" }).titulo).toBe("Nova entrada · Maré Auto");
    });

    it("sem título fica só o nome do sistema", () => {
        expect(planoDeMetadados({ titulo: null }).titulo).toBe(SUFIXO_DA_ABA);
        expect(planoDeMetadados({}).titulo).toBe(SUFIXO_DA_ABA);
    });

    it("tela interna não declara robots: o index.html e o nginx já cuidam", () => {
        expect(planoDeMetadados({ titulo: "Agenda" }).metas).toEqual([]);
    });

    it("página pública declara noindex e nofollow", () => {
        const plano = planoDeMetadados({ titulo: "Agendar", publica: true });

        expect(plano.metas).toContainEqual({ nome: "robots", valor: "noindex, nofollow" });
    });

    it("descrição entra só quando a tela informa uma", () => {
        expect(planoDeMetadados({ titulo: "Radar", descricao: "Sugestões de manutenção por IA." }).metas).toEqual([
            { nome: "description", valor: "Sugestões de manutenção por IA." },
        ]);

        // Sem descrição própria, a do `index.html` continua valendo — não se apaga o que havia.
        expect(planoDeMetadados({ titulo: "Radar" }).metas).toEqual([]);
    });

    it("pública com descrição declara as duas", () => {
        const plano = planoDeMetadados({ titulo: "Agendar", descricao: "Escolha um horário.", publica: true });

        expect(plano.metas.map((m) => m.nome)).toEqual(["description", "robots"]);
    });
});
