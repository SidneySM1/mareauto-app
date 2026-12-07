import { describe, expect, it } from "vitest";
import {
    CHECKLIST_STATE_COLORS,
    CHECKLIST_STATE_LABELS,
    CHECKLIST_STATE_ORDER,
    EXECUTION_STATUS_COLORS,
    EXECUTION_STATUS_LABELS,
    PART_REQUEST_STATUS_COLORS,
    PART_REQUEST_STATUS_LABELS,
    PATIO_ACTION_LABELS,
    PATIO_EMPTY_LABELS,
    PATIO_FILTER_LABELS,
    PAUSE_REASON_HINTS,
    PAUSE_REASON_LABELS,
    PAUSE_REASON_ORDER,
    WORK_LOG_TYPE_LABELS,
    cronometroLabel,
    duracaoLabel,
    progressoLabel,
    segundosDecorridos,
} from "@/lib/labels/execucao";

const ESTADOS = ["Ok", "Attention", "Replace", "Missing", "NotChecked"] as const;
const EXECUCOES = ["NotStarted", "InProgress", "Blocked", "Done", "Skipped"] as const;
const PEDIDOS = ["Requested", "Picked", "Delivered", "Cancelled"] as const;
const PAUSAS = ["WaitingPart", "WaitingApproval", "Break", "OtherJob", "Other"] as const;

describe("labels/execucao", () => {
    it("tem rótulo e cor para todo estado de checklist (DOMINIO §7)", () => {
        for (const estado of ESTADOS) {
            expect(CHECKLIST_STATE_LABELS[estado]).toBeTruthy();
            expect(CHECKLIST_STATE_COLORS[estado]).toBeTruthy();
        }
        // O controle oferece quatro; "NotChecked" é o estado de partida, não um botão.
        expect(CHECKLIST_STATE_ORDER).toEqual(["Ok", "Attention", "Replace", "Missing"]);
        expect(CHECKLIST_STATE_ORDER).not.toContain("NotChecked");
    });

    it("tem rótulo e cor para todo status de execução de item", () => {
        for (const status of EXECUCOES) {
            expect(EXECUTION_STATUS_LABELS[status]).toBeTruthy();
            expect(EXECUTION_STATUS_COLORS[status]).toBeTruthy();
        }
        // Vocabulário de oficina, não de software.
        expect(EXECUTION_STATUS_LABELS.Done).toBe("Feito");
        expect(EXECUTION_STATUS_LABELS.Skipped).toBe("Não feito");
    });

    it("tem rótulo e cor para todo status de pedido de peça", () => {
        for (const status of PEDIDOS) {
            expect(PART_REQUEST_STATUS_LABELS[status]).toBeTruthy();
            expect(PART_REQUEST_STATUS_COLORS[status]).toBeTruthy();
        }
        expect(PART_REQUEST_STATUS_LABELS.Requested).toBe("Pedida");
    });

    it("tem rótulo, dica e ordem para todo motivo de pausa", () => {
        for (const motivo of PAUSAS) {
            expect(PAUSE_REASON_LABELS[motivo]).toBeTruthy();
            expect(PAUSE_REASON_HINTS[motivo]).toBeTruthy();
        }
        expect([...PAUSE_REASON_ORDER].sort()).toEqual([...PAUSAS].sort());
        // "Esperando peça" vem primeiro: é o motivo que tem consequência na OS (RN-23).
        expect(PAUSE_REASON_ORDER[0]).toBe("WaitingPart");
    });

    it("tem rótulo para os tipos de apontamento e para as ações e filtros do pátio", () => {
        expect(WORK_LOG_TYPE_LABELS).toEqual({ Diagnosis: "Diagnóstico", Work: "Serviço", Rework: "Retrabalho" });
        for (const acao of ["iniciar", "pausar", "retomar", "marcar_pronto", "ver"]) {
            expect(PATIO_ACTION_LABELS[acao]).toBeTruthy();
        }
        for (const filtro of ["hoje", "todas", "aguardando_pecas"]) {
            expect(PATIO_FILTER_LABELS[filtro]).toBeTruthy();
            expect(PATIO_EMPTY_LABELS[filtro].title).toBeTruthy();
            expect(PATIO_EMPTY_LABELS[filtro].description).toBeTruthy();
        }
    });

    it("escreve duração curta, do jeito que cabe no card", () => {
        expect(duracaoLabel(0)).toBe("0 min");
        expect(duracaoLabel(null)).toBe("0 min");
        expect(duracaoLabel(45)).toBe("45 min");
        expect(duracaoLabel(60)).toBe("1h");
        expect(duracaoLabel(80)).toBe("1h20");
        expect(duracaoLabel(125)).toBe("2h05");
        // Minuto negativo não existe: relógio ajustado para trás não vira tempo negativo.
        expect(duracaoLabel(-5)).toBe("0 min");
    });

    it("formata o cronômetro em mm:ss e h:mm:ss", () => {
        expect(cronometroLabel(0)).toBe("00:00");
        expect(cronometroLabel(59)).toBe("00:59");
        expect(cronometroLabel(61)).toBe("01:01");
        expect(cronometroLabel(3_600)).toBe("1:00:00");
        expect(cronometroLabel(3_725)).toBe("1:02:05");
        expect(cronometroLabel(-10)).toBe("00:00");
    });

    it("conta os segundos a partir do relógio do SERVIDOR e nunca para trás (RN-21)", () => {
        const agora = Date.parse("2026-12-06T12:00:00Z");
        expect(segundosDecorridos("2026-12-06T11:58:30Z", agora)).toBe(90);
        expect(segundosDecorridos(null, agora)).toBe(0);
        expect(segundosDecorridos("texto inválido", agora)).toBe(0);
        // Início no futuro (celular do mecânico atrasado) devolve zero, não negativo.
        expect(segundosDecorridos("2026-12-06T12:05:00Z", agora)).toBe(0);
    });

    it("mostra o progresso dos itens como 3/5, sem passar do total", () => {
        expect(progressoLabel(3, 5)).toBe("3/5");
        expect(progressoLabel(0, 0)).toBe("0/0");
        expect(progressoLabel(7, 5)).toBe("5/5");
    });
});
