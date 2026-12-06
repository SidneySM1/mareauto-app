// TST-06: labels.ts cobre todos os status/enums globais.
import { describe, expect, it } from "vitest";
import { RADAR_PRIORITIES, SERVICE_ORDER_STATUSES, URGENCIES, USER_ROLES } from "@/lib/api/types";
import {
    MODULE_LABELS,
    RADAR_PRIORITY_LABELS,
    SERVICE_ORDER_STATUS_COLORS,
    SERVICE_ORDER_STATUS_LABELS,
    URGENCY_LABELS,
    USER_ROLE_LABELS,
    osNumero,
    statusLabel,
} from "./labels";

describe("labels", () => {
    it("todos os status da OS têm rótulo e cor", () => {
        for (const status of SERVICE_ORDER_STATUSES) {
            expect(SERVICE_ORDER_STATUS_LABELS[status]).toBeTruthy();
            expect(SERVICE_ORDER_STATUS_COLORS[status]).toBeTruthy();
        }
        expect(statusLabel("CheckedIn")).toBe("Recebido");
        expect(statusLabel("WaitingParts")).toBe("Aguardando peças");
    });

    it("todos os papéis, urgências e prioridades têm rótulo", () => {
        for (const role of USER_ROLES) expect(USER_ROLE_LABELS[role]).toBeTruthy();
        for (const urgency of URGENCIES) expect(URGENCY_LABELS[urgency]).toBeTruthy();
        for (const priority of RADAR_PRIORITIES) expect(RADAR_PRIORITY_LABELS[priority]).toBeTruthy();
        expect(Object.keys(MODULE_LABELS)).toEqual(expect.arrayContaining(["estoque", "financeiro", "comissao", "pesquisa", "radar", "filiais"]));
    });

    it("número da OS", () => {
        expect(osNumero(1234)).toBe("#1234");
    });
});
