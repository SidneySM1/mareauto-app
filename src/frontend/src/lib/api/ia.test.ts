// Contrato de rotas dos três usos de IA (IA.md §4, §5 e §6). O backend é escrito contra o MESMO
// documento, então uma rota digitada errado aqui é um 404 que só aparece em produção — este teste
// trava os caminhos, os verbos e o corpo.
import { beforeEach, describe, expect, it, vi } from "vitest";

const chamadas: { path: string; opts?: Record<string, unknown> }[] = [];

vi.mock("./client", () => ({
    request: (path: string, opts?: Record<string, unknown>) => {
        chamadas.push({ path, opts });
        return Promise.resolve({});
    },
}));

const { iaApi, iaKeys } = await import("./ia");

const OS = "11111111-1111-1111-1111-111111111111";

function ultima() {
    return chamadas[chamadas.length - 1];
}

beforeEach(() => {
    chamadas.length = 0;
});

describe("rotas de /api/ia", () => {
    it("lê o estado da integração sem gravar nada", async () => {
        await iaApi.estado();
        expect(ultima().path).toBe("/ia/estado");
        expect(ultima().opts?.method).toBeUndefined();
    });

    it("IA-01 manda a queixa não salva quando existe", async () => {
        await iaApi.diagnostico(OS);
        expect(ultima().path).toBe(`/ia/os/${OS}/diagnostico`);
        expect(ultima().opts?.method).toBe("POST");
        expect(ultima().opts?.body).toEqual({});

        await iaApi.diagnostico(OS, { texto: "range ao frear" });
        expect(ultima().opts?.body).toEqual({ texto: "range ao frear" });
    });

    it("IA-02 pede os itens da OS", async () => {
        await iaApi.itensDeOrcamento(OS);
        expect(ultima().path).toBe(`/ia/os/${OS}/itens-de-orcamento`);
        expect(ultima().opts?.method).toBe("POST");
    });

    it("IA-03 manda objetivo e instrução", async () => {
        await iaApi.mensagem(OS, { objetivo: "avisar_atraso", instrucao: "a peça atrasou" });
        expect(ultima().path).toBe(`/ia/os/${OS}/mensagem`);
        expect(ultima().opts?.method).toBe("POST");
        expect(ultima().opts?.body).toEqual({ objetivo: "avisar_atraso", instrucao: "a peça atrasou" });

        await iaApi.mensagem(OS);
        expect(ultima().opts?.body).toEqual({});
    });
});

describe("chaves de cache", () => {
    it("têm o tenant no escopo para invalidar o módulo inteiro", () => {
        expect(iaKeys.todas("t1")).toEqual(["ia", "t1"]);
        expect(iaKeys.estado("t1")).toEqual(["ia", "t1", "estado"]);
        // Sessão sem tenant não compartilha cache com a de outro login.
        expect(iaKeys.estado(undefined)).toEqual(["ia", null, "estado"]);
    });
});
