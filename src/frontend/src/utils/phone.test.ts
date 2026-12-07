import { describe, expect, it } from "vitest";
import { formatPhone, fromE164, fromWhatsAppId, isMobilePhone, isValidPhone, maskPhoneHidden, phoneDigits, telLink, toE164, whatsAppLink } from "./phone";

describe("phone", () => {
    it("extrai dígitos e tira o 55", () => {
        expect(phoneDigits("(85) 99999-0000")).toBe("85999990000");
        expect(phoneDigits("+55 85 99999-0000")).toBe("85999990000");
        expect(phoneDigits("5585999990000")).toBe("85999990000");
        expect(phoneDigits("558532120000")).toBe("8532120000");
        expect(phoneDigits("")).toBe("");
        expect(phoneDigits(null)).toBe("");
    });

    it("máscara enquanto digita", () => {
        expect(formatPhone("8")).toBe("(8");
        expect(formatPhone("85")).toBe("(85");
        expect(formatPhone("859")).toBe("(85) 9");
        expect(formatPhone("859999")).toBe("(85) 9999");
        expect(formatPhone("8599999")).toBe("(85) 9999-9");
        expect(formatPhone("8532120000")).toBe("(85) 3212-0000");
        expect(formatPhone("85999990000")).toBe("(85) 99999-0000");
        expect(formatPhone("5585999990000")).toBe("(85) 99999-0000");
    });

    it("valida com DDD e primeiro dígito", () => {
        expect(isValidPhone("(85) 99999-0000")).toBe(true);
        expect(isValidPhone("(85) 3212-0000")).toBe(true);
        expect(isValidPhone("(85) 89999-0000")).toBe(false);
        expect(isValidPhone("(00) 99999-0000")).toBe(false);
        expect(isValidPhone("(85) 9999-000")).toBe(false);
        expect(isValidPhone("(85) 1212-0000")).toBe(false);
        expect(isMobilePhone("(85) 99999-0000")).toBe(true);
        expect(isMobilePhone("(85) 3212-0000")).toBe(false);
    });

    it("converte para E.164 e volta", () => {
        expect(toE164("(85) 99999-0000")).toBe("5585999990000");
        expect(toE164("85999990000")).toBe("5585999990000");
        expect(toE164("5585999990000")).toBe("5585999990000");
        expect(toE164("123")).toBeNull();
        expect(fromE164("5585999990000")).toBe("(85) 99999-0000");
    });

    it("links e máscara oculta", () => {
        expect(whatsAppLink("(85) 99999-0000")).toBe("https://wa.me/5585999990000");
        expect(whatsAppLink("(85) 99999-0000", "Olá")).toBe("https://wa.me/5585999990000?text=Ol%C3%A1");
        expect(whatsAppLink("abc")).toBeNull();
        expect(telLink("(85) 99999-0000")).toBe("tel:+5585999990000");
        expect(maskPhoneHidden("5585999990000")).toBe("(85) 9****-0000");
        expect(maskPhoneHidden("8532120000")).toBe("(85) 3***-0000");
        expect(maskPhoneHidden("")).toBe("");
    });
});

describe("fromWhatsAppId", () => {
    it("devolve o nono dígito que o WhatsApp omite em conta antiga", () => {
        // Caso real: a conta de (85) 99430-8471 chega como 558594308471.
        expect(fromWhatsAppId("558594308471")).toBe("(85) 99430-8471");
    });

    it("não mexe em número que já vem com o nono dígito", () => {
        expect(fromWhatsAppId("5585994308471")).toBe("(85) 99430-8471");
    });

    it("não inventa nono dígito em telefone fixo", () => {
        // Assinante começando em 2–5 é fixo; pôr o 9 criaria um celular que não existe.
        expect(fromWhatsAppId("558533334444")).toBe("(85) 3333-4444");
        expect(fromWhatsAppId("551123456789")).toBe("(11) 2345-6789");
    });

    it("aceita os outros prefixos de celular antigo", () => {
        expect(fromWhatsAppId("558584308471")).toBe("(85) 98430-8471");
        expect(fromWhatsAppId("558574308471")).toBe("(85) 97430-8471");
    });

    it("vazio continua vazio", () => {
        expect(fromWhatsAppId(null)).toBe("");
        expect(fromWhatsAppId("")).toBe("");
    });
});
