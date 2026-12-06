import { describe, expect, it } from "vitest";
import { formatPlate, isPlateComplete, isValidPlate, looksLikePlate, maskPlate, normalizePlate, partialPlate, plateFormat } from "./plate";

describe("plate", () => {
    it("normaliza removendo hífen, espaços e caixa", () => {
        expect(normalizePlate("abc-1d23")).toBe("ABC1D23");
        expect(normalizePlate(" abc 1234 ")).toBe("ABC1234");
        expect(normalizePlate(null)).toBe("");
        expect(normalizePlate("ABC1D23XYZ")).toBe("ABC1D23");
    });

    it("reconhece Mercosul e antiga", () => {
        expect(plateFormat("ABC1D23")).toBe("Mercosul");
        expect(plateFormat("abc-1d23")).toBe("Mercosul");
        expect(plateFormat("ABC1234")).toBe("Old");
        expect(plateFormat("ABC-1234")).toBe("Old");
        expect(plateFormat("AB12345")).toBeNull();
        expect(plateFormat("ABCD123")).toBeNull();
        expect(plateFormat("ABC12D3")).toBeNull();
        expect(plateFormat("")).toBeNull();
        expect(isValidPlate("ABC1D23")).toBe(true);
        expect(isValidPlate("ABC1D2")).toBe(false);
    });

    it("formata com hífen", () => {
        expect(formatPlate("ABC1D23")).toBe("ABC-1D23");
        expect(formatPlate("ABC1234")).toBe("ABC-1234");
        expect(formatPlate("ABC")).toBe("ABC");
        expect(formatPlate("ABC1")).toBe("ABC-1");
    });

    it("máscara aceita só o que cabe na posição e põe o hífen", () => {
        expect(maskPlate("a")).toBe("A");
        expect(maskPlate("abc")).toBe("ABC");
        expect(maskPlate("abc1")).toBe("ABC-1");
        expect(maskPlate("abc1d")).toBe("ABC-1D");
        expect(maskPlate("abc1d23")).toBe("ABC-1D23");
        expect(maskPlate("abc1234")).toBe("ABC-1234");
        // letra onde só cabe dígito é ignorada sem apagar o resto
        expect(maskPlate("abcd")).toBe("ABC");
        expect(maskPlate("abc1dx3")).toBe("ABC-1D3");
        // dígito onde só cabe letra
        expect(maskPlate("1abc")).toBe("ABC");
        // além de 7 é cortado
        expect(maskPlate("abc1d2345")).toBe("ABC-1D23");
    });

    it("completa e parcial", () => {
        expect(isPlateComplete("ABC-1D23")).toBe(true);
        expect(isPlateComplete("ABC-1D2")).toBe(false);
        expect(partialPlate("ABC1D23")).toBe("ABC-1*23");
        expect(partialPlate("ABC1234")).toBe("ABC-1*34");
    });

    it("detecta texto que parece placa", () => {
        expect(looksLikePlate("abc1d23")).toBe(true);
        expect(looksLikePlate("ABC-1234")).toBe(true);
        expect(looksLikePlate("Sidney")).toBe(false);
        expect(looksLikePlate("85999990000")).toBe(false);
    });
});
