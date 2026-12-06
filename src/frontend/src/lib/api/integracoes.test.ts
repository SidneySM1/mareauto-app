// Garante o que a tela de Integrações assume: os 11 providers existem, cada um tem rótulo,
// as chaves de query são sempre ["integracoes", tenantId, ...] e os rótulos de estado cobrem
// todos os valores possíveis (nenhum "undefined" vazando para a interface).
import { describe, expect, it } from "vitest";
import { INTEGRATION_PROVIDERS, type IntegrationProvider, integracoesKeys } from "./integracoes";
import {
    INTEGRATION_PROVIDER_LABELS,
    INTEGRATION_STATUS_COLORS,
    INTEGRATION_STATUS_LABELS,
    WHATSAPP_ESTADO_AJUDA,
    WHATSAPP_ESTADO_COLORS,
    WHATSAPP_ESTADO_LABELS,
    integrationStatusLabel,
    segredoHint,
    whatsAppEstadoLabel,
} from "@/lib/labels/integracoes";

describe("providers de integração", () => {
    it("são exatamente os 11 cards da tela", () => {
        expect(INTEGRATION_PROVIDERS).toHaveLength(11);
        expect(new Set(INTEGRATION_PROVIDERS).size).toBe(11);
    });

    it("todos têm rótulo em pt-BR", () => {
        for (const provider of INTEGRATION_PROVIDERS) {
            expect(INTEGRATION_PROVIDER_LABELS[provider]).toBeTruthy();
        }
    });
});

describe("rótulos de estado", () => {
    it("traduzem os três status sem deixar o valor cru aparecer", () => {
        expect(INTEGRATION_STATUS_LABELS.Unknown).toBe("Não configurada");
        expect(INTEGRATION_STATUS_LABELS.Ok).toBe("Funcionando");
        expect(INTEGRATION_STATUS_LABELS.Error).toBe("Com erro");
        expect(integrationStatusLabel("Ok")).toBe("Funcionando");
    });

    it("dão cor a cada status", () => {
        expect(INTEGRATION_STATUS_COLORS.Ok).toBe("success");
        expect(INTEGRATION_STATUS_COLORS.Error).toBe("error");
        expect(INTEGRATION_STATUS_COLORS.Unknown).toBe("gray");
    });

    it("cobrem os cinco estados da sessão do WhatsApp com rótulo, cor e ajuda", () => {
        for (const estado of ["connected", "connecting", "disconnected", "hibernated", "unknown"] as const) {
            expect(WHATSAPP_ESTADO_LABELS[estado]).toBeTruthy();
            expect(WHATSAPP_ESTADO_COLORS[estado]).toBeTruthy();
            expect(WHATSAPP_ESTADO_AJUDA[estado]).toBeTruthy();
        }
    });

    it("estado desconhecido ou nulo nunca vira texto vazio", () => {
        expect(whatsAppEstadoLabel(null)).toBe("Desconhecido");
        expect(whatsAppEstadoLabel(undefined)).toBe("Desconhecido");
        expect(whatsAppEstadoLabel("xpto")).toBe("Desconhecido");
        expect(whatsAppEstadoLabel("connected")).toBe("Conectado");
    });
});

describe("dica do campo de segredo", () => {
    it("diz que deixar em branco mantém o valor gravado", () => {
        expect(segredoHint("c9e2")).toContain("c9e2");
        expect(segredoHint("c9e2")).toContain("manter");
    });

    it("sem valor gravado, avisa que está vazio", () => {
        expect(segredoHint(null)).toContain("Nenhum valor");
    });
});

describe("chaves do TanStack Query", () => {
    const tenant = "11111111-1111-1111-1111-111111111111";

    it("começam sempre por integracoes e o tenant", () => {
        const chaves = [
            integracoesKeys.todas(tenant),
            integracoesKeys.lista(tenant),
            integracoesKeys.detalhe(tenant, "uazapi"),
            integracoesKeys.statusWhatsApp(tenant),
            integracoesKeys.grupos(tenant),
            integracoesKeys.usoIa(tenant, "7d"),
            integracoesKeys.previaPix(tenant, 150),
        ];

        for (const chave of chaves) {
            expect(chave[0]).toBe("integracoes");
            expect(chave[1]).toBe(tenant);
        }
    });

    it("tenant ausente vira null em vez de undefined (chave estável no cache)", () => {
        expect(integracoesKeys.lista(undefined)[1]).toBeNull();
        expect(integracoesKeys.lista(null)[1]).toBeNull();
    });

    it("a chave da lista fica sob a do grupo, então invalidar o grupo invalida a lista", () => {
        const grupo = integracoesKeys.todas(tenant);
        const lista = integracoesKeys.lista(tenant);
        expect(lista.slice(0, grupo.length)).toEqual([...grupo]);
    });

    it("detalhes de providers diferentes não colidem", () => {
        const a = integracoesKeys.detalhe(tenant, "uazapi");
        const b = integracoesKeys.detalhe(tenant, "kyllm" satisfies IntegrationProvider);
        expect(a).not.toEqual(b);
    });
});
