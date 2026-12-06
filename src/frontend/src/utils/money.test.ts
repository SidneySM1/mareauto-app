import { describe, expect, it } from "vitest";
import { formatMoney, formatMoneyPlain, formatPercent, maskMoney, moneyFromMask, parseMoney, roundMoney } from "./money";

describe("money", () => {
    it("formata em R$ pt-BR", () => {
        expect(formatMoney(1289.9)).toBe("R$ 1.289,90");
        expect(formatMoney(0)).toBe("R$ 0,00");
        expect(formatMoney(-50)).toBe("-R$ 50,00");
        expect(formatMoney(null)).toBe("—");
        expect(formatMoney(undefined, { empty: "" })).toBe("");
        expect(formatMoney(10, { signed: true })).toBe("+R$ 10,00");
        expect(formatMoneyPlain(1289.9)).toBe("1.289,90");
        expect(formatMoneyPlain(null)).toBe("");
    });

    it("interpreta texto pt-BR e en-US", () => {
        expect(parseMoney("R$ 1.289,90")).toBe(1289.9);
        expect(parseMoney("1289,90")).toBe(1289.9);
        expect(parseMoney("1289.90")).toBe(1289.9);
        expect(parseMoney("1.289")).toBe(1289);
        expect(parseMoney("1.289.000")).toBe(1289000);
        expect(parseMoney("12.5")).toBe(12.5);
        expect(parseMoney("-30,00")).toBe(-30);
        expect(parseMoney("")).toBeNull();
        expect(parseMoney("abc")).toBeNull();
        expect(parseMoney(null)).toBeNull();
    });

    it("máscara por centavos", () => {
        expect(maskMoney("")).toBe("");
        expect(maskMoney("5")).toBe("0,05");
        expect(maskMoney("50")).toBe("0,50");
        expect(maskMoney("500")).toBe("5,00");
        expect(maskMoney("128990")).toBe("1.289,90");
        expect(maskMoney("1.289,90")).toBe("1.289,90");
        expect(maskMoney("000123")).toBe("1,23");
        expect(moneyFromMask("1.289,90")).toBe(1289.9);
        expect(moneyFromMask("")).toBeNull();
    });

    it("arredonda e formata percentual", () => {
        expect(roundMoney(0.1 + 0.2)).toBe(0.3);
        expect(roundMoney(189.905)).toBe(189.91);
        expect(formatPercent(8.5)).toBe("8,5%");
        expect(formatPercent(10)).toBe("10%");
        expect(formatPercent(null)).toBe("—");
    });
});
