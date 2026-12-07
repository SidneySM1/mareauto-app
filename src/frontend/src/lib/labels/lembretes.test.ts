import { describe, expect, it } from "vitest";
import type { ReminderChannel, ReminderStatus, ReminderType } from "@/lib/api/types";
import {
    ABAS_DE_LEMBRETE,
    DIAS_PARA_ADIAR,
    horaDeLembrete,
    REMINDER_CHANNEL_LABELS,
    REMINDER_CHANNEL_OPTIONS,
    REMINDER_STATUS_COLORS,
    REMINDER_STATUS_LABELS,
    REMINDER_TYPE_CHIPS,
    REMINDER_TYPE_LABELS,
    REMINDER_TYPE_ORDER,
    dataHoraDeLembrete,
    reminderChannelLabel,
    reminderStatusLabel,
    reminderTypeLabel,
    tomDoVencimentoDeLembrete,
    vencimentoDeLembrete,
} from "@/lib/labels/lembretes";

// Os dez tipos, os cinco estados e os três canais de DOMINIO §7. A lista literal é de propósito:
// se o domínio ganhar um valor novo, o teste quebra e alguém escreve o rótulo em português — em vez
// de a tela mostrar "PostDeliveryFollowUp" ao dono da oficina.
const TIPOS: ReminderType[] = [
    "MaintenanceDue",
    "PostDeliveryFollowUp",
    "QuoteFollowUp",
    "WarrantyExpiring",
    "Birthday",
    "AppointmentReminder",
    "ReadyNotCollected",
    "MileageUpdate",
    "ContactFollowUp",
    "Custom",
];

const SITUACOES: ReminderStatus[] = ["Pending", "Sent", "Done", "Cancelled", "Snoozed"];
const CANAIS: ReminderChannel[] = ["WhatsApp", "InApp", "Both"];

describe("rótulos dos lembretes", () => {
    it("traduz todos os tipos, com rótulo longo e chip curto", () => {
        for (const tipo of TIPOS) {
            expect(REMINDER_TYPE_LABELS[tipo], tipo).toBeTruthy();
            expect(REMINDER_TYPE_CHIPS[tipo], tipo).toBeTruthy();
            // O chip tem de caber na barra de filtro.
            expect(REMINDER_TYPE_CHIPS[tipo].length, tipo).toBeLessThanOrEqual(14);
        }
        expect(reminderTypeLabel("MaintenanceDue")).toBe("Manutenção preventiva");
        expect(reminderTypeLabel("PostDeliveryFollowUp")).toBe("Retorno pós-entrega");
    });

    it("traduz todas as situações e dá uma cor para cada", () => {
        for (const status of SITUACOES) {
            expect(REMINDER_STATUS_LABELS[status], status).toBeTruthy();
            expect(REMINDER_STATUS_COLORS[status], status).toBeTruthy();
        }
        expect(reminderStatusLabel("Pending")).toBe("Na fila");
        expect(reminderStatusLabel("Snoozed")).toBe("Adiado");
    });

    it("traduz os canais e oferece os três no formulário", () => {
        for (const canal of CANAIS) expect(REMINDER_CHANNEL_LABELS[canal], canal).toBeTruthy();
        expect(reminderChannelLabel("InApp")).toBe("Só tarefa interna");
        expect(REMINDER_CHANNEL_OPTIONS.map((o) => o.id)).toEqual(CANAIS);
    });

    it("ordena os chips sem esquecer nem repetir nenhum tipo", () => {
        expect([...REMINDER_TYPE_ORDER].sort()).toEqual([...TIPOS].sort());
        expect(new Set(REMINDER_TYPE_ORDER).size).toBe(TIPOS.length);
    });

    it("tem as quatro abas da fila, começando em Hoje", () => {
        expect(ABAS_DE_LEMBRETE.map((a) => a.id)).toEqual(["hoje", "atrasados", "semana", "todos"]);
    });

    it("descreve o vencimento em palavras", () => {
        expect(vencimentoDeLembrete(0)).toBe("hoje");
        expect(vencimentoDeLembrete(1)).toBe("amanhã");
        expect(vencimentoDeLembrete(5)).toBe("em 5 dias");
        expect(vencimentoDeLembrete(-1)).toBe("atrasado 1 dia");
        expect(vencimentoDeLembrete(-3)).toBe("atrasado 3 dias");
        expect(vencimentoDeLembrete(null)).toBe("sem data");
        expect(vencimentoDeLembrete(undefined)).toBe("sem data");
    });

    it("destaca o atrasado e esmaece o futuro", () => {
        expect(tomDoVencimentoDeLembrete(-2)).toBe("warning");
        expect(tomDoVencimentoDeLembrete(0)).toBe("default");
        expect(tomDoVencimentoDeLembrete(3)).toBe("muted");
        expect(tomDoVencimentoDeLembrete(null)).toBe("muted");
    });

    it("formata data e hora e não quebra com valor inválido", () => {
        // Horário local de quem olha; o teste afirma o formato, não o fuso.
        expect(dataHoraDeLembrete("2026-12-07T12:00:00Z")).toMatch(/^\d{2}\/\d{2}\/\d{4},? \d{2}:\d{2}$/);
        expect(horaDeLembrete("2026-12-07T12:00:00Z")).toMatch(/^\d{2}:\d{2}$/);
        expect(dataHoraDeLembrete(null)).toBe("—");
        expect(horaDeLembrete("nem data")).toBe("—");
    });

    it("oferece atalhos de adiamento com dias coerentes", () => {
        expect(DIAS_PARA_ADIAR.map((o) => o.dias)).toEqual([1, 3, 7, 30]);
        for (const opcao of DIAS_PARA_ADIAR) {
            expect(opcao.label).toBeTruthy();
            // A API aceita de 1 a 365 dias (ReminderService.AdiarAsync).
            expect(opcao.dias).toBeGreaterThanOrEqual(1);
            expect(opcao.dias).toBeLessThanOrEqual(365);
        }
    });
});
