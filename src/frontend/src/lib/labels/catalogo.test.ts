import { describe, expect, it } from "vitest";
import { garantiaLabel, horasParaMinutos, minutosParaHoras, tempoLabel, unidadeLabel } from "@/lib/labels/catalogo";

describe("rótulos do catálogo", () => {
    it("mostra tempo em horas e minutos", () => {
        expect(tempoLabel(30)).toBe("30 min");
        expect(tempoLabel(60)).toBe("1 h");
        expect(tempoLabel(90)).toBe("1 h 30 min");
        expect(tempoLabel(240)).toBe("4 h");
        expect(tempoLabel(0)).toBe("—");
        expect(tempoLabel(null)).toBe("—");
    });

    it("converte minutos e horas nos dois sentidos", () => {
        expect(minutosParaHoras(90)).toBe(1.5);
        expect(minutosParaHoras(30)).toBe(0.5);
        expect(minutosParaHoras(null)).toBeNull();
        expect(horasParaMinutos(1.5)).toBe(90);
        expect(horasParaMinutos(0.25)).toBe(15);
        expect(horasParaMinutos(null)).toBe(0);
    });

    it("descreve a garantia do item", () => {
        expect(garantiaLabel(90, 5000)).toBe("90 dias ou 5.000 km");
        expect(garantiaLabel(1, null)).toBe("1 dia");
        expect(garantiaLabel(null, 10000)).toBe("10.000 km");
        expect(garantiaLabel(null, null)).toBe("Sem garantia");
    });

    it("traduz a unidade da peça e devolve a própria quando é customizada", () => {
        expect(unidadeLabel("UN")).toBe("Unidade");
        expect(unidadeLabel("l")).toBe("Litro");
        expect(unidadeLabel("GALAO")).toBe("GALAO");
        expect(unidadeLabel(null)).toBe("");
    });
});
