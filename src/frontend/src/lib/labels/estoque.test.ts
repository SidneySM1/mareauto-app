import { describe, expect, it } from "vitest";
import type { PurchaseOrderStatus, StockMovementType } from "@/lib/api/types";
import {
    ABAS_DO_ESTOQUE,
    COMPRAS_VAZIO,
    COMPRA_STATUS_COLORS,
    COMPRA_STATUS_DO_FILTRO,
    COMPRA_STATUS_LABELS,
    ESTOQUE_FORNECEDORES_HREF,
    ESTOQUE_VAZIO,
    MAX_ITENS_DE_COMPRA,
    MAX_MOTIVO_DE_MOVIMENTO,
    MOVIMENTO_TIPOS_MANUAIS,
    MOVIMENTO_TIPO_COLORS,
    MOVIMENTO_TIPO_HINTS,
    MOVIMENTO_TIPO_LABELS,
    MOVIMENTO_TIPO_SINAL,
    TOM_DO_SALDO_CLASSES,
    TOM_DO_SALDO_COLORS,
    dataDeEstoque,
    dataDePrevisao,
    dataHoraDeMovimento,
    quantidadeComSinal,
    quantidadeDePeca,
    statusDeCompra,
    tipoDeMovimento,
    tomDoSaldo,
} from "@/lib/labels/estoque";

// Os enums do módulo, escritos à mão, EXATAMENTE como DOMINIO §7 os define. Copiar do próprio
// `Record` que está sendo testado não testaria nada: a lista tem de ser independente para o teste
// acusar valor faltando (o sintoma de um `Record` incompleto é a tela mostrar "undefined").
const TIPOS_DE_MOVIMENTO: StockMovementType[] = ["In", "Out", "Adjustment", "Reservation", "ReservationRelease", "Return"];
const STATUS_DE_COMPRA: PurchaseOrderStatus[] = ["Draft", "Sent", "PartiallyReceived", "Received", "Cancelled"];

describe("labels/estoque — cobertura dos enums (DOMINIO §7)", () => {
    it.each(TIPOS_DE_MOVIMENTO)("tem rótulo, cor e sinal para o tipo %s", (tipo) => {
        expect(MOVIMENTO_TIPO_LABELS[tipo]).toBeTruthy();
        expect(MOVIMENTO_TIPO_COLORS[tipo]).toBeTruthy();
        expect(MOVIMENTO_TIPO_SINAL[tipo]).toBeTruthy();
        expect(tipoDeMovimento(tipo)).toBe(MOVIMENTO_TIPO_LABELS[tipo]);
    });

    it("não tem tipo sobrando nos Records", () => {
        expect(Object.keys(MOVIMENTO_TIPO_LABELS).sort()).toEqual([...TIPOS_DE_MOVIMENTO].sort());
        expect(Object.keys(MOVIMENTO_TIPO_COLORS).sort()).toEqual([...TIPOS_DE_MOVIMENTO].sort());
    });

    it.each(STATUS_DE_COMPRA)("tem rótulo e cor para a situação de compra %s", (status) => {
        expect(COMPRA_STATUS_LABELS[status]).toBeTruthy();
        expect(COMPRA_STATUS_COLORS[status]).toBeTruthy();
        expect(statusDeCompra(status)).toBe(COMPRA_STATUS_LABELS[status]);
    });

    it("o filtro de compras cobre as cinco situações, na ordem do fluxo", () => {
        expect(COMPRA_STATUS_DO_FILTRO.map((s) => s.id)).toEqual(STATUS_DE_COMPRA);
    });
});

describe("labels/estoque — tipos manuais", () => {
    it("aceita só Entrada, Baixa, Ajuste e Devolução (API §17)", () => {
        // Reserva e liberação nascem de pedido de peça do pátio, nunca de digitação — o servidor
        // recusa com `operacao_invalida` se forem enviadas.
        expect(MOVIMENTO_TIPOS_MANUAIS).toEqual(["In", "Out", "Adjustment", "Return"]);
        expect(MOVIMENTO_TIPOS_MANUAIS).not.toContain("Reservation");
        expect(MOVIMENTO_TIPOS_MANUAIS).not.toContain("ReservationRelease");
    });

    it("cada tipo manual tem dica explicando quando usar", () => {
        for (const tipo of MOVIMENTO_TIPOS_MANUAIS) expect(MOVIMENTO_TIPO_HINTS[tipo]).toBeTruthy();
    });

    it("a dica da Entrada fala do custo, porque é o único tipo que mexe no custo médio", () => {
        expect(MOVIMENTO_TIPO_HINTS.In).toMatch(/custo/i);
        // A devolução volta pelo custo com que saiu: a dica tem de dizer isso, senão alguém digita
        // o preço novo e o custo médio da peça sobe sem compra nenhuma ter acontecido.
        expect(MOVIMENTO_TIPO_HINTS.Return).toMatch(/custo médio/i);
    });
});

describe("labels/estoque — abas e atalho de fornecedores", () => {
    it("tem quatro abas, com Pedidos de peça primeiro", () => {
        // TELAS §3.19: "390: pedidos primeiro, estoquista andando".
        expect(ABAS_DO_ESTOQUE.map((a) => a.id)).toEqual(["pedidos", "saldos", "movimentos", "reposicao"]);
    });

    it("Fornecedores é atalho para o catálogo, não aba", () => {
        // A entidade `Supplier` é do catálogo (CAT-06): uma segunda tela aqui daria duas validações.
        expect(ABAS_DO_ESTOQUE.map((a) => String(a.id))).not.toContain("fornecedores");
        expect(ESTOQUE_FORNECEDORES_HREF).toBe("/catalogo?aba=fornecedores");
    });

    it("cada aba tem texto de estado vazio que diz o que fazer", () => {
        for (const aba of ABAS_DO_ESTOQUE) {
            expect(ESTOQUE_VAZIO[aba.id].title).toBeTruthy();
            expect(ESTOQUE_VAZIO[aba.id].description.length).toBeGreaterThan(20);
        }
        expect(COMPRAS_VAZIO.title).toBeTruthy();
    });
});

describe("labels/estoque — quantidade", () => {
    it("formata inteiro sem casas e fracionado com vírgula", () => {
        expect(quantidadeDePeca(3, "UN")).toBe("3 UN");
        expect(quantidadeDePeca(1.5, "L")).toBe("1,5 L");
        expect(quantidadeDePeca(0.25, "KG")).toBe("0,25 KG");
    });

    it("sem unidade devolve só o número", () => {
        expect(quantidadeDePeca(4)).toBe("4");
    });

    it("arredonda em três casas, como a coluna decimal(12,3) do banco", () => {
        expect(quantidadeDePeca(1.2345, "L")).toBe("1,235 L");
    });

    it("vazio e inválido viram travessão, nunca NaN na tela", () => {
        expect(quantidadeDePeca(null)).toBe("—");
        expect(quantidadeDePeca(undefined)).toBe("—");
        expect(quantidadeDePeca(Number.NaN)).toBe("—");
    });

    it("zero é zero, não travessão", () => {
        // "0 UN" é informação; travessão em cima de zero esconderia a peça que acabou.
        expect(quantidadeDePeca(0, "UN")).toBe("0 UN");
    });

    it("o sinal do extrato vem do tipo do movimento", () => {
        expect(quantidadeComSinal("In", 10, "L")).toBe("+10 L");
        expect(quantidadeComSinal("Out", -4, "L")).toBe("−4 L");
        expect(quantidadeComSinal("Return", 1, "L")).toBe("+1 L");
        expect(quantidadeComSinal("Reservation", 2, "UN")).toBe("+2 UN");
        expect(quantidadeComSinal("ReservationRelease", -2, "UN")).toBe("−2 UN");
    });

    it("o ajuste mostra o sinal do delta, que pode ser para os dois lados", () => {
        expect(quantidadeComSinal("Adjustment", 3, "UN")).toBe("+3 UN");
        expect(quantidadeComSinal("Adjustment", -3, "UN")).toBe("−3 UN");
    });
});

describe("labels/estoque — tom do saldo", () => {
    it("vermelho abaixo do mínimo, amarelo no limite, neutro acima", () => {
        expect(tomDoSaldo(1, 5)).toBe("error");
        // Chegar NO mínimo já é hora de comprar; esperar ficar abaixo é esperar o carro parar.
        expect(tomDoSaldo(5, 5)).toBe("warning");
        expect(tomDoSaldo(9, 5)).toBe("default");
    });

    it("peça sem mínimo cadastrado nunca fica em alerta", () => {
        expect(tomDoSaldo(0, null)).toBe("default");
        expect(tomDoSaldo(0, undefined)).toBe("default");
        expect(tomDoSaldo(0, 0)).toBe("default");
    });

    it("cada tom tem cor de selo e classe de texto", () => {
        for (const tom of ["error", "warning", "default"] as const) {
            expect(TOM_DO_SALDO_COLORS[tom]).toBeTruthy();
            expect(TOM_DO_SALDO_CLASSES[tom]).toBeTruthy();
            // Tokens semânticos, nunca cor literal (CONTEXTO §5.1).
            expect(TOM_DO_SALDO_CLASSES[tom]).not.toMatch(/gray-|red-|blue-|yellow-/);
        }
    });
});

describe("labels/estoque — datas", () => {
    it("dataDeEstoque devolve YYYY-MM-DD e anda no tempo", () => {
        expect(dataDeEstoque(0)).toMatch(/^\d{4}-\d{2}-\d{2}$/);
        const hoje = new Date(dataDeEstoque(0)).getTime();
        const amanha = new Date(dataDeEstoque(1)).getTime();
        expect(amanha - hoje).toBe(86_400_000);
    });

    it("dataDePrevisao formata em pt-BR e explica a ausência", () => {
        expect(dataDePrevisao("2026-12-07")).toBe("07/12/2026");
        expect(dataDePrevisao(null)).toBe("sem previsão");
        expect(dataDePrevisao("")).toBe("sem previsão");
    });

    it("dataHoraDeMovimento é dia/mês hora:minuto e tolera lixo", () => {
        expect(dataHoraDeMovimento("2026-12-05T13:00:00Z")).toMatch(/^\d{2}\/\d{2},? \d{2}:\d{2}$/);
        expect(dataHoraDeMovimento(null)).toBe("—");
        expect(dataHoraDeMovimento("não é data")).toBe("—");
    });
});

describe("labels/estoque — limites espelham o backend", () => {
    it("motivo do movimento tem o tamanho da coluna stock_movements.reason", () => {
        expect(MAX_MOTIVO_DE_MOVIMENTO).toBe(200);
    });

    it("itens por compra espelham PurchaseService.MaxItens", () => {
        expect(MAX_ITENS_DE_COMPRA).toBe(100);
    });
});
