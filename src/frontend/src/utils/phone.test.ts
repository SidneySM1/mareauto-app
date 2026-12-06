import { describe, expect, it } from "vitest";
import { formatPhone, fromE164, isMobilePhone, isValidPhone, maskPhoneHidden, phoneDigits, telLink, toE164, whatsAppLink } from "./phone";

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
