// As faixas do NPS e os formatos da tela são duplicados no back (`NpsCategorias`, `Rotulos.Pesquisa`)
// e aqui. Estes testes travam a cópia: se uma das pontas mudar, a outra quebra em vez de divergir
// em silêncio na tela.
import { describe, expect, it } from "vitest";
import {
    formatMediaNota,
    formatNps,
    formatTaxaDeResposta,
    NOTA_DETRATOR,
    NOTA_PROMOTOR,
    NPS_CATEGORY_COLORS,
    NPS_CATEGORY_LABELS,
    npsCategoryDe,
    npsCategoryLabel,
    notaColor,
    PERIODOS_PESQUISA,
    periodoParaDatas,
    pesquisaDataFormatada,
} from "./pesquisa";

describe("faixas do NPS", () => {
    it.each([
        [0, "Detractor"],
        [6, "Detractor"],
        [7, "Passive"],
        [8, "Passive"],
        [9, "Promoter"],
        [10, "Promoter"],
    ] as const)("nota %i é %s", (nota, esperada) => {
        expect(npsCategoryDe(nota)).toBe(esperada);
    });

    it("usa as mesmas constantes do backend", () => {
        expect(NOTA_PROMOTOR).toBe(9);
        expect(NOTA_DETRATOR).toBe(6);
    });

    it("tem rótulo e cor para toda faixa", () => {
        for (const faixa of ["Promoter", "Passive", "Detractor"] as const) {
            expect(NPS_CATEGORY_LABELS[faixa]).toBeTruthy();
            expect(NPS_CATEGORY_COLORS[faixa]).toBeTruthy();
        }
        expect(npsCategoryLabel("Detractor")).toBe("Detrator");
        expect(notaColor(10)).toBe("success");
        expect(notaColor(7)).toBe("warning");
        expect(notaColor(3)).toBe("error");
    });
});

describe("formatos da tela", () => {
    it("NPS vem com sinal e sem resposta vira travessão", () => {
        expect(formatNps(42)).toBe("+42");
        expect(formatNps(0)).toBe("0");
        expect(formatNps(-15)).toBe("-15");
        expect(formatNps(null)).toBe("—");
        expect(formatNps(undefined)).toBe("—");
    });

    it("média sai com uma casa em pt-BR", () => {
        expect(formatMediaNota(8.4)).toBe("8,4");
        expect(formatMediaNota(10)).toBe("10,0");
        expect(formatMediaNota(null)).toBe("—");
    });

    it("taxa de resposta é inteira", () => {
        expect(formatTaxaDeResposta(83.3)).toBe("83%");
        expect(formatTaxaDeResposta(null)).toBe("—");
    });

    it("data inválida não vira 'Invalid Date' na tela", () => {
        expect(pesquisaDataFormatada(null)).toBe("—");
        expect(pesquisaDataFormatada("não é data")).toBe("—");
        expect(pesquisaDataFormatada("2026-12-06T14:03:00Z", "America/Sao_Paulo")).toBe("06/12/2026, 11:03");
    });
});

describe("período em chips", () => {
    it("olha para trás a partir de hoje", () => {
        const hoje = new Date("2026-12-06T12:00:00Z");

        expect(periodoParaDatas("30", hoje)).toEqual({ de: "2026-11-06", ate: "2026-12-06" });
        expect(periodoParaDatas("365", hoje)).toEqual({ de: "2025-12-06", ate: "2026-12-06" });
    });

    it("'Tudo' não manda filtro de data", () => {
        expect(periodoParaDatas("tudo")).toEqual({ de: null, ate: null });
    });

    it("todo chip tem rótulo", () => {
        expect(PERIODOS_PESQUISA.every((p) => p.label.length > 0)).toBe(true);
    });
});
