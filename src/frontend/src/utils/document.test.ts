import { describe, expect, it } from "vitest";
import { documentError, documentType, formatCnpj, formatCpf, formatDocument, isValidCnpj, isValidCpf, isValidDocument, maskDocument } from "./document";

describe("document", () => {
    it("valida CPF", () => {
        expect(isValidCpf("123.456.789-09")).toBe(true);
        expect(isValidCpf("12345678909")).toBe(true);
        expect(isValidCpf("529.982.247-25")).toBe(true);
        expect(isValidCpf("123.456.789-00")).toBe(false);
        expect(isValidCpf("111.111.111-11")).toBe(false);
        expect(isValidCpf("1234567890")).toBe(false);
        expect(isValidCpf("")).toBe(false);
    });

    it("valida CNPJ", () => {
        expect(isValidCnpj("11.222.333/0001-81")).toBe(true);
        expect(isValidCnpj("11222333000181")).toBe(true);
        expect(isValidCnpj("12.345.678/0001-95")).toBe(true);
        expect(isValidCnpj("12.345.678/0001-99")).toBe(false);
        expect(isValidCnpj("00.000.000/0000-00")).toBe(false);
        expect(isValidCnpj("1122233300018")).toBe(false);
    });

    it("detecta tipo e valida pelo tamanho", () => {
        expect(documentType("12345678909")).toBe("cpf");
        expect(documentType("12345678000195")).toBe("cnpj");
        expect(documentType("123")).toBeNull();
        expect(isValidDocument("529.982.247-25")).toBe(true);
        expect(isValidDocument("11.222.333/0001-81")).toBe(true);
        expect(isValidDocument("123")).toBe(false);
    });

    it("formata e mascara", () => {
        expect(formatCpf("12345678909")).toBe("123.456.789-09");
        expect(formatCpf("12345")).toBe("123.45");
        expect(formatCnpj("12345678000199")).toBe("12.345.678/0001-99");
        expect(formatCnpj("123456789")).toBe("12.345.678/9");
        expect(maskDocument("12345678909")).toBe("123.456.789-09");
        expect(maskDocument("123456789091")).toBe("12.345.678/9091");
        expect(maskDocument("12345678000199")).toBe("12.345.678/0001-99");
        expect(maskDocument("12345678909123", "cpf")).toBe("123.456.789-09");
        expect(maskDocument("123", "cnpj")).toBe("12.3");
        expect(formatDocument("12345678909")).toBe("123.456.789-09");
        expect(formatDocument("abc")).toBe("abc");
    });

    it("mensagens de erro", () => {
        expect(documentError("")).toBeNull();
        expect(documentError("529.982.247-25")).toBeNull();
        expect(documentError("123.456.789-00")).toBe("CPF inválido. Confira os dígitos.");
        expect(documentError("12.345.678/0001-99")).toBe("CNPJ inválido. Confira os dígitos.");
        expect(documentError("1234")).toBe("Informe um CPF (11 dígitos) ou CNPJ (14 dígitos).");
    });
});
