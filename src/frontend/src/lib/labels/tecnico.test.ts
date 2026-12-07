// Os rótulos do módulo tecnico são duplicados no back (`TiposDeLink`) e aqui. Estes testes travam a
// cópia: se uma das pontas mudar, a outra quebra em vez de divergir em silêncio na tela — um tipo
// que virasse `undefined` no mapa deixaria o selo da lista em branco e nada apontaria o motivo.
//
// `dominioDoLink` é o que mais importa: é a única pista honesta de PARA ONDE o toque leva (a lista
// mostra títulos escritos pela própria oficina, e nada neles diz qual vai para o YouTube). Ele roda
// sobre dado colado por gente, então não pode lançar.
import { describe, expect, it } from "vitest";
import type { TechnicalLinkKind } from "@/lib/api/tecnico";
import {
    ABAS_DO_ACERVO,
    AVISO_SO_LINK,
    TECHNICAL_LINK_KIND_CHIPS,
    TECHNICAL_LINK_KIND_COLORS,
    TECHNICAL_LINK_KIND_LABELS,
    TECHNICAL_LINK_KIND_ORDER,
    VAZIO_ARQUIVADOS,
    VAZIO_DO_ACERVO,
    dominioDoLink,
    sistemaRotulo,
    tipoDeLinkItems,
    usadoEm,
    usosDoLink,
} from "./tecnico";

/** Os oito tipos de API.md §26, na ordem do documento. */
const TIPOS: TechnicalLinkKind[] = ["manual", "diagrama", "vista_explodida", "torque", "boletim", "procedimento_proprio", "video", "outro"];

describe("tipos de link", () => {
    it("tem os oito de API.md §26, na mesma ordem, com rótulo, chip e cor", () => {
        expect(TECHNICAL_LINK_KIND_ORDER).toEqual(TIPOS);
        expect(Object.keys(TECHNICAL_LINK_KIND_LABELS)).toEqual(TIPOS);
        expect(Object.keys(TECHNICAL_LINK_KIND_CHIPS)).toEqual(TIPOS);
        expect(Object.keys(TECHNICAL_LINK_KIND_COLORS)).toEqual(TIPOS);
    });

    it("usa a palavra da oficina, não a tradução do enum", () => {
        expect(TECHNICAL_LINK_KIND_LABELS.vista_explodida).toBe("Vista explodida");
        expect(TECHNICAL_LINK_KIND_LABELS.procedimento_proprio).toBe("Procedimento da oficina");
        expect(TECHNICAL_LINK_KIND_LABELS.diagrama).toBe("Diagrama elétrico");
    });

    it("o chip é mais curto que o rótulo — a barra de filtro não cabe oito nomes longos", () => {
        for (const tipo of TIPOS) {
            expect(TECHNICAL_LINK_KIND_CHIPS[tipo].length).toBeLessThanOrEqual(TECHNICAL_LINK_KIND_LABELS[tipo].length);
        }
    });

    it("só o procedimento da casa é brand: é o que a oficina produz e deve querer aumentar", () => {
        expect(TECHNICAL_LINK_KIND_COLORS.procedimento_proprio).toBe("brand");
        const quantosBrand = TIPOS.filter((t) => TECHNICAL_LINK_KIND_COLORS[t] === "brand").length;
        expect(quantosBrand).toBe(1);
    });

    it("os items do Select vêm na forma { id, label } (CONTEXTO §5.2)", () => {
        expect(tipoDeLinkItems).toHaveLength(8);
        expect(tipoDeLinkItems[0]).toEqual({ id: "manual", label: "Manual de serviço" });
    });
});

describe("abas do acervo", () => {
    it("tem Todos, Da oficina e Arquivados", () => {
        expect(ABAS_DO_ACERVO.map((a) => a.id)).toEqual(["todos", "da_casa", "arquivados"]);
    });

    it("o texto vazio de Arquivados explica que remover não apaga", () => {
        // É o que impede alguém de abrir defeito dizendo "apaguei e o link continua lá".
        expect(VAZIO_ARQUIVADOS.descricao).toContain("não é apagado");
        expect(VAZIO_DO_ACERVO.descricao).toContain("buscas prontas");
    });
});

describe("aviso de que nada é hospedado", () => {
    it("diz as duas coisas: guarda o endereço, e o conteúdo é licenciado", () => {
        // APIS-EXTERNAS-VERIFICADAS §8. Se este texto sumir, o dono tenta subir o PDF.
        expect(AVISO_SO_LINK).toContain("endereço");
        expect(AVISO_SO_LINK).toContain("licenciado");
    });
});

describe("usos do link", () => {
    it("diz 'Nunca usado' em vez de 'Usado 0 vezes'", () => {
        expect(usosDoLink(0)).toBe("Nunca usado");
        expect(usosDoLink(-1)).toBe("Nunca usado");
    });

    it("concorda em número", () => {
        expect(usosDoLink(1)).toBe("Usado 1 vez");
        expect(usosDoLink(2)).toBe("Usado 2 vezes");
    });

    it("separa milhar no padrão pt-BR", () => {
        expect(usosDoLink(1234)).toContain("1.234");
    });
});

describe("usadoEm", () => {
    it("formata a data no padrão pt-BR", () => {
        expect(usadoEm("2026-12-07T13:30:00Z")).toMatch(/^\d{2}\/\d{2}\/2026$/);
    });

    it("nulo e lixo não quebram a lista", () => {
        expect(usadoEm(null)).toBeNull();
        expect(usadoEm("nunca")).toBeNull();
    });
});

describe("dominioDoLink", () => {
    it("mostra o domínio sem o www", () => {
        expect(dominioDoLink("https://www.youtube.com/results?search_query=x")).toBe("youtube.com");
        expect(dominioDoLink("https://duckduckgo.com/?q=diagrama&iax=images")).toBe("duckduckgo.com");
    });

    it("não lança com URL inválida (a lista não pode quebrar por um dado velho)", () => {
        expect(() => dominioDoLink("isso não é link")).not.toThrow();
        expect(dominioDoLink("isso não é link")).toContain("isso");
    });
});

describe("sistemaRotulo", () => {
    it("o servidor grava em minúsculas e a tela mostra com maiúscula", () => {
        expect(sistemaRotulo("elétrica")).toBe("Elétrica");
        expect(sistemaRotulo("injeção eletrônica")).toBe("Injeção eletrônica");
    });

    it("nulo, vazio e só espaço somem em vez de virar selo vazio", () => {
        expect(sistemaRotulo(null)).toBeNull();
        expect(sistemaRotulo(undefined)).toBeNull();
        expect(sistemaRotulo("   ")).toBeNull();
    });
});
