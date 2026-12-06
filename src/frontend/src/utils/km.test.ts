import { describe, expect, it } from "vitest";
import { formatKm, formatKmShort, kmLowerWarning, maskKm, parseKm } from "./km";

describe("km", () => {
    it("formata com milhar e unidade", () => {
        expect(formatKm(146900)).toBe("146.900 km");
        expect(formatKm(146900, { unit: false })).toBe("146.900");
        expect(formatKm(0)).toBe("0 km");
        expect(formatKm(null)).toBe("—");
        expect(formatKm(undefined, { empty: "sem km" })).toBe("sem km");
    });

    it("versão curta", () => {
        expect(formatKmShort(146900)).toBe("147 mil km");
        expect(formatKmShort(8500)).toBe("8,5 mil km");
        expect(formatKmShort(900)).toBe("900 km");
        expect(formatKmShort(null)).toBe("—");
    });

    it("interpreta e mascara", () => {
        expect(parseKm("146.900")).toBe(146900);
        expect(parseKm("146900 km")).toBe(146900);
        expect(parseKm("")).toBeNull();
        expect(maskKm("146900")).toBe("146.900");
        expect(maskKm("0001200")).toBe("1.200");
        expect(maskKm("")).toBe("");
        expect(maskKm("12345678")).toBe("1.234.567");
    });

    it("aviso de km menor", () => {
        expect(kmLowerWarning(147000, 146900)).toBeNull();
        expect(kmLowerWarning(146900, 146900)).toBeNull();
        expect(kmLowerWarning(140000, 146900)).toBe("Km menor que o último registrado (146.900).");
        expect(kmLowerWarning(null, 146900)).toBeNull();
    });
});
