// Rótulos e formatadores do módulo `orcamento`. O que importa aqui: nenhum enum de DOMINIO §7 fica
// sem rótulo, os textos são os que o CLIENTE lê (não jargão de banco) e os cálculos de espera e
// validade não quebram com nulo.
import { describe, expect, it } from "vitest";
import {
    APPROVAL_STATUS_COLORS,
    APPROVAL_STATUS_LABELS,
    ITEM_BLOQUEIO_LABELS,
    ITEM_EXECUCAO_COLORS,
    ITEM_EXECUCAO_LABELS,
    GRUPO_PUBLICO_LABELS,
    PART_SOURCING_LABELS,
    QUOTE_ITEM_SOURCE_LABELS,
    QUOTE_ITEM_TYPE_LABELS,
    QUOTE_REJECTION_REASONS,
    QUOTE_REJECTION_REASON_LABELS,
    QUOTE_STATUS_COLORS,
    QUOTE_STATUS_LABELS,
    URGENCY_COLORS,
    URGENCY_HINTS,
    VALIDADES_SUGERIDAS,
    aguardandoHa,
    diasParaVencer,
    esperandoDemais,
    quoteRejectionReasonLabel,
    quoteStatusLabel,
    validadeLabel,
} from "./orcamento";

describe("rótulos dos enums de DOMINIO §7", () => {
    it("cobre os 7 status do orçamento, com cor para cada um", () => {
        const esperados = ["Draft", "Sent", "PartiallyApproved", "Approved", "Rejected", "Expired", "Superseded"];
        expect(Object.keys(QUOTE_STATUS_LABELS).sort()).toEqual([...esperados].sort());
        expect(Object.keys(QUOTE_STATUS_COLORS).sort()).toEqual([...esperados].sort());
        expect(Object.values(QUOTE_STATUS_LABELS).every((t) => t.length > 0)).toBe(true);
    });

    it("cobre os 5 tipos de item e as 6 origens", () => {
        expect(Object.keys(QUOTE_ITEM_TYPE_LABELS).sort()).toEqual(
            ["Discount", "Fee", "Labor", "Part", "ThirdParty"].sort(),
        );
        expect(Object.keys(QUOTE_ITEM_SOURCE_LABELS).sort()).toEqual(
            ["Ai", "Checklist", "Kit", "Manual", "Radar", "Warranty"].sort(),
        );
    });

    it("cobre aprovação, execução, bloqueio e origem da peça", () => {
        expect(Object.keys(APPROVAL_STATUS_LABELS).sort()).toEqual(["Approved", "Deferred", "Pending", "Rejected"].sort());
        expect(Object.keys(APPROVAL_STATUS_COLORS)).toHaveLength(4);
        expect(Object.keys(ITEM_EXECUCAO_LABELS).sort()).toEqual(
            ["Blocked", "Done", "InProgress", "NotStarted", "Skipped"].sort(),
        );
        expect(Object.keys(ITEM_EXECUCAO_COLORS)).toHaveLength(5);
        expect(Object.keys(ITEM_BLOQUEIO_LABELS).sort()).toEqual(["Approval", "Part", "ThirdParty"].sort());
        expect(Object.keys(PART_SOURCING_LABELS).sort()).toEqual(["CustomerSupplied", "Purchase", "Stock"].sort());
    });

    it("usa as palavras do cliente, não as do banco", () => {
        expect(QUOTE_ITEM_TYPE_LABELS.ThirdParty).toBe("Serviço de terceiro");
        expect(APPROVAL_STATUS_LABELS.Deferred).toBe("Fica para depois");
        expect(APPROVAL_STATUS_LABELS.Pending).toBe("Aguardando cliente");
        expect(ITEM_EXECUCAO_LABELS.Skipped).toBe("Não executado");
        expect(quoteStatusLabel("PartiallyApproved")).toBe("Aprovado em parte");
    });

    it("tem cor e dica para as três urgências", () => {
        expect(Object.keys(URGENCY_COLORS).sort()).toEqual(["Optional", "Recommended", "Safety"].sort());
        expect(URGENCY_COLORS.Safety).toBe("error");
        expect(Object.values(URGENCY_HINTS).every((t) => t.length > 10)).toBe(true);
    });

    it("tem os quatro motivos de recusa de TELAS §3.32, na ordem da tela", () => {
        expect(QUOTE_REJECTION_REASONS).toEqual(["TooExpensive", "WillThink", "Elsewhere", "Other"]);
        expect(Object.keys(QUOTE_REJECTION_REASON_LABELS)).toHaveLength(4);
        expect(quoteRejectionReasonLabel("TooExpensive")).toBe("Achei caro");
        expect(quoteRejectionReasonLabel("Elsewhere")).toBe("Vou fazer em outro lugar");
    });

    it("nomeia os dois blocos do link público e as validades da tela", () => {
        expect(GRUPO_PUBLICO_LABELS.recomendadoAgora).toBe("Recomendado agora");
        expect(GRUPO_PUBLICO_LABELS.podeEsperar).toBe("Pode esperar");
        expect(VALIDADES_SUGERIDAS).toEqual([3, 7, 15]);
    });
});

describe("espera do cliente (ORC-04)", () => {
    const agora = new Date("2026-12-06T12:00:00Z");

    it("mostra minutos, horas e dias", () => {
        expect(aguardandoHa("2026-12-06T11:30:00Z", agora)).toBe("30 min");
        expect(aguardandoHa("2026-12-06T10:00:00Z", agora)).toBe("2 h");
        expect(aguardandoHa("2026-12-01T12:00:00Z", agora)).toBe("5 dias");
    });

    it("devolve nulo sem data e não quebra com texto inválido", () => {
        expect(aguardandoHa(null, agora)).toBeNull();
        expect(aguardandoHa(undefined, agora)).toBeNull();
        expect(aguardandoHa("nao-e-data", agora)).toBeNull();
    });

    it("marca atenção só depois de 24 h", () => {
        expect(esperandoDemais("2026-12-06T11:00:00Z", agora)).toBe(false);
        expect(esperandoDemais("2026-12-05T11:00:00Z", agora)).toBe(true);
        expect(esperandoDemais(null, agora)).toBe(false);
    });
});

describe("validade (RN-18)", () => {
    const agora = new Date("2026-12-06T12:00:00Z");

    it("conta os dias que faltam e o atraso", () => {
        expect(diasParaVencer("2026-12-13T12:00:00Z", agora)).toBe(7);
        expect(diasParaVencer("2026-12-05T12:00:00Z", agora)).toBe(-1);
        expect(diasParaVencer(null, agora)).toBeNull();
    });

    it("diz 'vale até' no futuro e 'venceu em' no passado", () => {
        expect(validadeLabel("2026-12-13T12:00:00Z", agora)).toContain("vale até");
        expect(validadeLabel("2026-12-01T12:00:00Z", agora)).toContain("venceu em");
        expect(validadeLabel(null, agora)).toBeNull();
    });
});
