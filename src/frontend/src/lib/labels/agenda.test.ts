import { describe, expect, it } from "vitest";
import type { AppointmentSource, AppointmentStatus, BayType } from "@/lib/api/types";
import {
    APPOINTMENT_CANCEL_REASONS,
    APPOINTMENT_SOURCE_LABELS,
    APPOINTMENT_STATUS_COLORS,
    APPOINTMENT_STATUS_LABELS,
    BAY_TYPE_LABELS,
    appointmentSourceLabel,
    appointmentStatusColor,
    appointmentStatusLabel,
    bayTypeLabel,
    dateLabel,
    durationLabel,
    longDateLabel,
    weekdayLabel,
    weekdayShortLabel,
    workingHoursLabel,
} from "@/lib/labels/agenda";

// Os enums de DOMINIO §7; listados aqui para o teste falhar se alguém acrescentar valor sem rótulo.
const STATUSES: AppointmentStatus[] = ["Scheduled", "Confirmed", "Arrived", "NoShow", "Cancelled"];
const SOURCES: AppointmentSource[] = ["Phone", "WhatsApp", "WalkIn", "Radar", "Portal"];
const BAY_TYPES: BayType[] = ["Lift", "Pit", "Alignment", "Floor", "Outdoor", "Bodyshop"];

describe("labels/agenda", () => {
    it("tem rótulo e cor para toda situação de agendamento", () => {
        for (const status of STATUSES) {
            expect(APPOINTMENT_STATUS_LABELS[status]).toBeTruthy();
            expect(APPOINTMENT_STATUS_COLORS[status]).toBeTruthy();
            expect(appointmentStatusLabel(status)).toBe(APPOINTMENT_STATUS_LABELS[status]);
            expect(appointmentStatusColor(status)).toBe(APPOINTMENT_STATUS_COLORS[status]);
        }
        // Decisão 16 do PLANO: não existe "Completed" na agenda.
        expect(Object.keys(APPOINTMENT_STATUS_LABELS)).not.toContain("Completed");
    });

    it("tem rótulo para toda origem e todo tipo de baia", () => {
        for (const source of SOURCES) expect(appointmentSourceLabel(source)).toBe(APPOINTMENT_SOURCE_LABELS[source]);
        for (const tipo of BAY_TYPES) expect(bayTypeLabel(tipo)).toBe(BAY_TYPE_LABELS[tipo]);
    });

    it("usa os motivos de cancelamento de T08", () => {
        expect(APPOINTMENT_CANCEL_REASONS.map((m) => m.id)).toEqual(["no_show", "cliente_desistiu", "outro"]);
    });

    it("mostra a duração como a recepção fala", () => {
        expect(durationLabel(30)).toBe("30 min");
        expect(durationLabel(60)).toBe("1h");
        expect(durationLabel(90)).toBe("1h30");
        expect(durationLabel(135)).toBe("2h15");
        expect(durationLabel(120)).toBe("2h");
    });

    it("formata datas sem depender do fuso do navegador", () => {
        expect(dateLabel("2026-12-08")).toBe("08/12");
        expect(dateLabel("2026-12-08", true)).toBe("08/12/2026");
        // 08/12/2026 é uma terça-feira.
        expect(longDateLabel("2026-12-08")).toBe("Terça, 08/12");
    });

    it("nomeia os dias da semana com 0 = domingo", () => {
        expect(weekdayLabel(0)).toBe("Domingo");
        expect(weekdayLabel(6)).toBe("Sábado");
        expect(weekdayShortLabel(1)).toBe("Seg");
    });

    it("resume o horário de funcionamento", () => {
        expect(workingHoursLabel("08:00", "18:00", false)).toBe("08:00 às 18:00");
        expect(workingHoursLabel("08:00", "18:00", true)).toBe("Fechado");
        expect(workingHoursLabel(null, null, false)).toBe("Fechado");
    });
});
