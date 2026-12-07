// Os rótulos e as contas do financeiro que a TELA faz sozinha. Duas delas têm de bater com o
// backend caractere a caractere, e é por isso que este arquivo existe:
//   · `dividirEmParcelas` espelha `ReceivableService.MontarParcelas` — a prévia do "pagar depois"
//     mostra o que vai ser gravado, então o centavo da sobra tem de cair na MESMA parcela;
//   · `vencimentoDaParcela` espelha `Rotulos.VencimentoDaParcela` — o texto aparece na lista vindo da
//     API e, no card do celular, montado aqui.
import { describe, expect, it } from "vitest";
import {
    PAGAMENTO_FORMAS,
    STATUS_DO_FILTRO,
    aceitaParcelamento,
    dataDeVencimento,
    dividirEmParcelas,
    formaDePagamento,
    hojeMaisDias,
    pedeReferencia,
    periodoAtual,
    periodosRecentes,
    rotuloDoPeriodo,
    somarMeses,
    statusDaParcela,
    tomDoVencimentoDaParcela,
    vencimentoDaParcela,
} from "./financeiro";

describe("rótulos", () => {
    it("traduz forma de pagamento e situação de parcela", () => {
        expect(formaDePagamento("Pix")).toBe("PIX");
        expect(formaDePagamento("Credit")).toBe("Cartão de crédito");
        expect(statusDaParcela("Overdue")).toBe("Vencida");
        expect(statusDaParcela("Pending")).toBe("Em aberto");
    });

    it("tem rótulo próprio para toda forma de pagamento do domínio", () => {
        // 8 formas em DOMINIO §7. Um Select com dois itens "Cartão" ou um item vazio é bug de tela,
        // então o teste cobra rótulo não vazio e sem repetição — "Boleto" traduzir para "Boleto" é
        // legítimo (é a palavra em português).
        expect(PAGAMENTO_FORMAS).toHaveLength(8);
        const rotulos = PAGAMENTO_FORMAS.map(formaDePagamento);
        for (const rotulo of rotulos) expect(rotulo.trim().length).toBeGreaterThan(0);
        expect(new Set(rotulos).size).toBe(rotulos.length);
    });

    it("só o crédito parcela", () => {
        expect(aceitaParcelamento("Credit")).toBe(true);
        expect(aceitaParcelamento("Debit")).toBe(false);
        expect(aceitaParcelamento("Pix")).toBe(false);
    });

    it("pede referência onde há o que conciliar", () => {
        expect(pedeReferencia("Pix")).toBe(true);
        expect(pedeReferencia("Check")).toBe(true);
        expect(pedeReferencia("Cash")).toBe(false);
    });
});

describe("vencimento", () => {
    it("formata a data sem deslocar por fuso", () => {
        // `new Date("2027-03-06")` é meia-noite UTC e viraria 05/03 em fuso negativo.
        expect(dataDeVencimento("2027-03-06")).toBe("06/03/2027");
        expect(dataDeVencimento("2027-03-06T00:00:00Z")).toBe("06/03/2027");
        expect(dataDeVencimento(null)).toBe("—");
        expect(dataDeVencimento("")).toBe("—");
    });

    it("descreve o atraso como a oficina fala", () => {
        expect(vencimentoDaParcela(0)).toBe("vence hoje");
        expect(vencimentoDaParcela(-1)).toBe("vence amanhã");
        expect(vencimentoDaParcela(-9)).toBe("vence em 9 dias");
        expect(vencimentoDaParcela(1)).toBe("venceu ontem");
        expect(vencimentoDaParcela(3)).toBe("venceu há 3 dias");
        expect(vencimentoDaParcela(null)).toBe("sem prazo");
    });

    it("pinta de erro o atrasado e de aviso o que vence em até 7 dias", () => {
        expect(tomDoVencimentoDaParcela(2)).toBe("error");
        expect(tomDoVencimentoDaParcela(0)).toBe("warning");
        expect(tomDoVencimentoDaParcela(-7)).toBe("warning");
        expect(tomDoVencimentoDaParcela(-30)).toBe("default");
        expect(tomDoVencimentoDaParcela(null)).toBe("default");
    });
});

describe("dividirEmParcelas", () => {
    it("divide exato quando dá", () => {
        const parcelas = dividirEmParcelas(900, 3, "2027-01-10");
        expect(parcelas.map((p) => p.valor)).toEqual([300, 300, 300]);
        expect(parcelas.map((p) => p.vencimento)).toEqual(["2027-01-10", "2027-02-10", "2027-03-10"]);
    });

    it("joga o centavo da sobra na última parcela (igual ao backend)", () => {
        const parcelas = dividirEmParcelas(1000, 3, "2027-01-10");
        expect(parcelas.map((p) => p.valor)).toEqual([333.33, 333.33, 333.34]);
        expect(parcelas.reduce((soma, p) => soma + p.valor, 0)).toBeCloseTo(1000, 2);
    });

    it("soma sempre o saldo, em qualquer divisão", () => {
        for (const saldo of [0.01, 19.99, 189.9, 1289.9, 7777.77]) {
            for (const qtd of [1, 2, 3, 4, 5, 6, 7, 12]) {
                const soma = dividirEmParcelas(saldo, qtd, "2027-01-31").reduce((s, p) => s + p.valor, 0);
                expect(soma).toBeCloseTo(saldo, 2);
            }
        }
    });

    it("limita entre 1 e 24 parcelas", () => {
        expect(dividirEmParcelas(100, 0, "2027-01-10")).toHaveLength(1);
        expect(dividirEmParcelas(100, 99, "2027-01-10")).toHaveLength(24);
    });
});

describe("somarMeses", () => {
    it("anda de mês em mês virando o ano", () => {
        expect(somarMeses("2026-11-10", 1)).toBe("2026-12-10");
        expect(somarMeses("2026-11-10", 2)).toBe("2027-01-10");
        expect(somarMeses("2026-12-05", 12)).toBe("2027-12-05");
    });

    it("dia 31 em mês curto cai no último dia, como num carnê de papel", () => {
        expect(somarMeses("2027-01-31", 1)).toBe("2027-02-28");
        expect(somarMeses("2028-01-31", 1)).toBe("2028-02-29");
        expect(somarMeses("2027-03-31", 1)).toBe("2027-04-30");
    });
});

describe("período", () => {
    it("usa AAAA-MM e o rótulo em português", () => {
        expect(periodoAtual(new Date(2026, 11, 6))).toBe("2026-12");
        expect(rotuloDoPeriodo("2026-12")).toBe("dezembro de 2026");
        expect(rotuloDoPeriodo("2027-01")).toBe("janeiro de 2027");
    });

    it("devolve o texto como veio quando não é período", () => {
        expect(rotuloDoPeriodo("dezembro")).toBe("dezembro");
        expect(rotuloDoPeriodo("2026-13")).toBe("2026-13");
        expect(rotuloDoPeriodo(null)).toBe("");
    });

    it("lista os últimos períodos do mais recente", () => {
        const periodos = periodosRecentes(3, new Date(2027, 0, 15));
        expect(periodos).toEqual(["2027-01", "2026-12", "2026-11"]);
    });
});

describe("hojeMaisDias", () => {
    it("soma dias sem passar pelo fuso", () => {
        expect(hojeMaisDias(0, new Date(2026, 11, 6))).toBe("2026-12-06");
        expect(hojeMaisDias(30, new Date(2026, 11, 6))).toBe("2027-01-05");
        expect(hojeMaisDias(-1, new Date(2027, 0, 1))).toBe("2026-12-31");
    });
});

describe("filtros de A receber", () => {
    it('"Em aberto" pede as duas situações abertas, "Todas" não filtra', () => {
        expect(STATUS_DO_FILTRO.abertas).toEqual(["Pending", "Overdue"]);
        expect(STATUS_DO_FILTRO.vencidas).toEqual(["Overdue"]);
        expect(STATUS_DO_FILTRO.todas).toBeNull();
    });
});
