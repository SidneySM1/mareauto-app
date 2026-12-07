// Os rótulos de garantia são duplicados no back (`Rotulos.Garantia`) e aqui. Estes testes travam a
// cópia: se uma das pontas mudar, a outra quebra em vez de divergir em silêncio na tela.
//
// O caso de `dataDeGarantia` é o que mais importa: `EndsAt` é DateOnly ("2027-03-06") e passar isso
// por `new Date()` o interpreta como UTC — em qualquer fuso negativo (o Brasil todo) a tela mostraria
// o dia ANTERIOR, e uma garantia pareceria vencida um dia antes.
import { describe, expect, it } from "vitest";
import {
    ABAS_DE_GARANTIA,
    dataDeGarantia,
    DIAS_DE_AVISO_DE_GARANTIA,
    kmDeGarantia,
    MAX_MOTIVO_ANULACAO,
    STATUS_DA_ABA,
    tomDoVencimento,
    validadeDeGarantia,
    vencimentoDeGarantia,
    WARRANTY_STATUS_COLORS,
    WARRANTY_STATUS_LABELS,
    warrantyStatusLabel,
} from "./garantia";

describe("situação da garantia", () => {
    it("tem rótulo e cor para as quatro situações de DOMINIO §7", () => {
        expect(Object.keys(WARRANTY_STATUS_LABELS)).toEqual(["Active", "Expired", "Claimed", "Void"]);
        expect(Object.keys(WARRANTY_STATUS_COLORS)).toEqual(["Active", "Expired", "Claimed", "Void"]);
    });

    it("usa a palavra da oficina, não a tradução do enum", () => {
        expect(warrantyStatusLabel("Active")).toBe("Vigente");
        expect(warrantyStatusLabel("Expired")).toBe("Vencida");
        expect(warrantyStatusLabel("Claimed")).toBe("Acionada");
        expect(warrantyStatusLabel("Void")).toBe("Anulada");
    });
});

describe("data sem hora", () => {
    it("não desloca o dia por causa do fuso", () => {
        expect(dataDeGarantia("2027-03-06")).toBe("06/03/2027");
        expect(dataDeGarantia("2027-01-01")).toBe("01/01/2027");
    });

    it("aceita o ISO completo que a API possa devolver", () => {
        expect(dataDeGarantia("2027-03-06T00:00:00Z")).toBe("06/03/2027");
    });

    it.each([null, undefined, "", "sei-la"])("vira travessão quando não há data (%s)", (valor) => {
        expect(dataDeGarantia(valor as string | null)).toBe("—");
    });
});

describe("km", () => {
    it("usa separador de milhar pt-BR", () => {
        expect(kmDeGarantia(152010)).toBe("152.010 km");
        expect(kmDeGarantia(0)).toBe("0 km");
    });

    it("vira travessão sem limite", () => {
        expect(kmDeGarantia(null)).toBe("—");
    });
});

describe("validade (RN-27: vale a primeira condição atingida)", () => {
    it("mostra as duas condições quando existem", () => {
        expect(validadeDeGarantia("2027-03-06", 152010)).toBe("até 06/03/2027 ou 152.010 km");
    });

    it("mostra só o prazo em garantia sem km", () => {
        expect(validadeDeGarantia("2027-03-06", null)).toBe("até 06/03/2027");
    });

    it("mostra só o km em garantia sem prazo", () => {
        expect(validadeDeGarantia(null, 10000)).toBe("até 10.000 km");
    });

    it("diz 'sem limite' quando não há nenhum dos dois", () => {
        expect(validadeDeGarantia(null, null)).toBe("sem limite");
    });
});

describe("vencimento", () => {
    it.each([
        [null, "sem prazo"],
        [0, "vence hoje"],
        [1, "vence amanhã"],
        [9, "vence em 9 dias"],
        [-1, "venceu ontem"],
        [-3, "venceu há 3 dias"],
    ])("%s → %s", (dias, esperado) => {
        expect(vencimentoDeGarantia(dias as number | null)).toBe(esperado);
    });

    it("destaca em amarelo só o que vence em até 7 dias", () => {
        expect(tomDoVencimento(7)).toBe("warning");
        expect(tomDoVencimento(8)).toBe("default");
        expect(tomDoVencimento(-1)).toBe("muted");
        expect(tomDoVencimento(null)).toBe("default");
    });
});

describe("abas de /garantias (TELAS §3.21)", () => {
    it("tem as cinco abas com a janela de aviso no rótulo", () => {
        expect(ABAS_DE_GARANTIA.map((a) => a.id)).toEqual(["vigentes", "expirando", "acionadas", "expiradas", "anuladas"]);
        expect(ABAS_DE_GARANTIA[1].label).toContain(String(DIAS_DE_AVISO_DE_GARANTIA));
    });

    it("cada aba pede uma situação à API (expirando filtra as vigentes)", () => {
        expect(STATUS_DA_ABA.vigentes).toEqual(["Active"]);
        expect(STATUS_DA_ABA.expirando).toEqual(["Active"]);
        expect(STATUS_DA_ABA.acionadas).toEqual(["Claimed"]);
        expect(STATUS_DA_ABA.expiradas).toEqual(["Expired"]);
        expect(STATUS_DA_ABA.anuladas).toEqual(["Void"]);
    });

    it("a janela de aviso é a de NOTIFICACOES §3 (15 dias)", () => {
        expect(DIAS_DE_AVISO_DE_GARANTIA).toBe(15);
    });
});

describe("motivo da anulação", () => {
    it("respeita o limite de VoidReason string(120)", () => {
        expect(MAX_MOTIVO_ANULACAO).toBe(120);
    });
});
