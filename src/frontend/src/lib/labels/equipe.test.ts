import { describe, expect, it } from "vitest";
import { MEMBRO_STATUSES } from "@/lib/api/equipe";
import { USER_ROLES } from "@/lib/api/types";
import { MEMBRO_STATUS_COLORS, MEMBRO_STATUS_LABELS, PAPEL_ITEMS, membroStatusLabel, papeisAtribuiveis, ultimoAcessoLabel } from "@/lib/labels/equipe";

describe("labels/equipe", () => {
    it("tem rótulo e cor para todo status de membro", () => {
        for (const status of MEMBRO_STATUSES) {
            expect(MEMBRO_STATUS_LABELS[status]).toBeTruthy();
            expect(MEMBRO_STATUS_COLORS[status]).toBeTruthy();
            expect(membroStatusLabel(status)).toBe(MEMBRO_STATUS_LABELS[status]);
        }
    });

    it("lista os 8 papéis na ordem canônica", () => {
        expect(PAPEL_ITEMS.map((p) => p.id)).toEqual([...USER_ROLES]);
        expect(PAPEL_ITEMS[0]).toEqual({ id: "Owner", label: "Dono" });
    });

    it("só o dono pode atribuir o papel de dono", () => {
        expect(papeisAtribuiveis("Owner").map((p) => p.id)).toContain("Owner");
        expect(papeisAtribuiveis("Manager").map((p) => p.id)).not.toContain("Owner");
        expect(papeisAtribuiveis(null).map((p) => p.id)).not.toContain("Owner");
    });

    it("descreve o último acesso em português", () => {
        expect(ultimoAcessoLabel(null)).toBe("Nunca entrou");
        expect(ultimoAcessoLabel(new Date().toISOString())).toBe("Hoje");
        expect(ultimoAcessoLabel(new Date(Date.now() - 86_400_000).toISOString())).toBe("Ontem");
        expect(ultimoAcessoLabel(new Date(Date.now() - 3 * 86_400_000).toISOString())).toBe("Há 3 dias");
        // Mais de 30 dias cai na data cheia (dd/mm/aaaa).
        expect(ultimoAcessoLabel(new Date(Date.now() - 400 * 86_400_000).toISOString())).toMatch(/^\d{2}\/\d{2}\/\d{4}$/);
    });
});
