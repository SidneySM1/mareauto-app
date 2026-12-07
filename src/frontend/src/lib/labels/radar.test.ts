// Rótulos do Radar. Dois riscos reais:
//   · um código de sinal sem rótulo deixaria o FILTRO do painel mostrando `brake_pads_overdue` cru
//     para o atendente, e os 23 códigos vêm de DOMINIO §5.2 — mudar a tabela sem mudar o mapa é a
//     forma mais fácil de quebrar isso;
//   · `RADAR_PRIORITY_LABELS` vive em `labels/base.ts`. Se alguém redefinir aqui, o barril
//     (`export *`) não dá erro de compilação: deixa o nome INDEFINIDO em quem importa. Por isso o
//     teste confere que este módulo NÃO exporta a prioridade.
import { describe, expect, it } from "vitest";
import type { NotApplicableReason, RadarSuggestionStatus } from "@/lib/api/types";
import { RADAR_PRIORITIES } from "@/lib/api/types";
import { radarPriorityLabel } from "@/lib/labels/base";
import * as radar from "@/lib/labels/radar";

/** Os 23 códigos de DOMINIO §5.2, escritos à mão: é a cópia independente que denuncia divergência. */
const CODIGOS_DO_DOMINIO = [
    "brake_pads_overdue",
    "timing_belt_overdue",
    "brake_fluid_overdue",
    "tires_worn",
    "safety_item_rejected",
    "safety_checklist_replace",
    "oil_overdue",
    "filters_overdue",
    "spark_plugs_overdue",
    "battery_aging",
    "general_inspection_overdue",
    "recommended_item_rejected",
    "customer_reactivation",
    "plan_due_soon",
    "alignment_overdue",
    "coolant_overdue",
    "transmission_fluid_overdue",
    "no_record_high_km",
    "warranty_expiring",
    "seasonal",
    "relationship_touch",
    "mileage_stale",
    "review_request",
];

describe("sinais", () => {
    it("tem rótulo para os 23 códigos de DOMINIO §5.2", () => {
        expect(radar.RADAR_SIGNAL_CODES).toHaveLength(23);
        expect([...radar.RADAR_SIGNAL_CODES].sort()).toEqual([...CODIGOS_DO_DOMINIO].sort());

        for (const codigo of CODIGOS_DO_DOMINIO) {
            const rotulo = radar.radarSignalLabel(codigo);
            expect(rotulo, codigo).not.toBe(codigo);
            expect(rotulo.length, codigo).toBeGreaterThan(3);
        }
    });

    it("código desconhecido devolve o próprio código em vez de vazio", () => {
        expect(radar.radarSignalLabel("inventado")).toBe("inventado");
    });
});

describe("situações e motivos", () => {
    it("cobre os cinco status de RadarSuggestionStatus", () => {
        const status: RadarSuggestionStatus[] = ["Queued", "Matched", "Snoozed", "NotApplicable", "Expired"];
        for (const s of status) {
            expect(radar.RADAR_STATUS_LABELS[s], s).toBeTruthy();
            expect(radar.radarStatusLabel(s), s).toBe(radar.RADAR_STATUS_LABELS[s]);
        }
    });

    it("cobre os cinco motivos de não se aplica, com rótulo e EFEITO", () => {
        const motivos: NotApplicableReason[] = ["DoneElsewhere", "VehicleSold", "WrongData", "CustomerDeclined", "Other"];

        expect(radar.NOT_APPLICABLE_REASONS).toHaveLength(5);
        for (const motivo of motivos) {
            expect(radar.NOT_APPLICABLE_REASON_LABELS[motivo], motivo).toBeTruthy();
            // O efeito é o que a tela mostra ANTES de confirmar: três motivos mudam dados de verdade.
            expect(radar.NOT_APPLICABLE_REASON_EFFECTS[motivo], motivo).toBeTruthy();
            expect(radar.notApplicableReasonLabel(motivo)).toBe(radar.NOT_APPLICABLE_REASON_LABELS[motivo]);
        }
    });
});

describe("prioridade", () => {
    it("tem cor de chip e de evidência para as quatro faixas", () => {
        for (const faixa of RADAR_PRIORITIES) {
            expect(radar.RADAR_PRIORITY_COLORS[faixa], faixa).toBeTruthy();
            expect(radar.RADAR_PRIORITY_CHIP[faixa], faixa).toBeTruthy();
            expect(radar.RADAR_EVIDENCE_COLORS[faixa], faixa).toBeTruthy();
        }
    });

    it("não redefine o rótulo da prioridade (ele é da fundação)", () => {
        expect("RADAR_PRIORITY_LABELS" in radar).toBe(false);
        expect("radarPriorityLabel" in radar).toBe(false);
        // E a fundação continua respondendo:
        expect(radarPriorityLabel("Critical")).toBe("Crítica");
    });

    it("nenhuma classe de chip usa cor literal do Tailwind", () => {
        for (const classes of Object.values(radar.RADAR_PRIORITY_CHIP)) {
            expect(classes).not.toMatch(/\b(bg|text)-(red|orange|yellow|green|blue|gray|slate|neutral)-\d{2,3}\b/);
        }
    });
});

describe("adiamento e tons", () => {
    it("oferece 7/30/90 dias, com 30 como padrão", () => {
        expect([...radar.RADAR_SNOOZE_DAYS]).toEqual([7, 30, 90]);
        expect(radar.RADAR_SNOOZE_DEFAULT).toBe(30);
    });

    it("traduz o prazo para a linguagem da recepção", () => {
        expect(radar.radarSnoozeLabel(7)).toBe("1 semana");
        expect(radar.radarSnoozeLabel(30)).toBe("1 mês");
        expect(radar.radarSnoozeLabel(90)).toBe("3 meses");
    });

    it("tem os três tons do Regenerar (IA-R2)", () => {
        expect(radar.RADAR_TONES.map((t) => t.id)).toEqual(["curto", "caloroso", "direto"]);
    });
});

describe("origens e textos de estado", () => {
    it("traduz as origens dos sinais e cai em 'Histórico' no desconhecido", () => {
        expect(radar.radarSourceLabel("MaintenancePlan")).toBe("Plano preventivo");
        expect(radar.radarSourceLabel("ChecklistResult")).toBe("Checklist");
        expect(radar.radarSourceLabel("QuoteItem")).toBe("Orçamento");
        expect(radar.radarSourceLabel(null)).toBe("Histórico");
        expect(radar.radarSourceLabel("Coisa")).toBe("Histórico");
    });

    it("tem texto para todo estado do deck (TELAS §5.6)", () => {
        for (const chave of ["vazioTitulo", "vazioDescricao", "erroTitulo", "semWhatsapp", "semIa", "chipAutomatico", "semAutorizacao", "offline"] as const) {
            expect(radar.RADAR_TEXTS[chave], chave).toBeTruthy();
        }
    });

    it("tem a legenda dos atalhos do desktop", () => {
        const legenda = radar.RADAR_SHORTCUTS.map((a) => a.label).join(" ");
        expect(legenda).toContain("Match");
        expect(legenda).toContain("Pular");
        expect(legenda).toContain("Adiar");
    });
});
