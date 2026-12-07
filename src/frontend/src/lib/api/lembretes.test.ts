// A camada de API dos lembretes tem duas regras fáceis de quebrar sem ninguém perceber:
//   · os filtros de LISTA viram query string, e `tipo`/`status` vão como lista separada por vírgula
//     (é o que o backend faz parse em `LembretesEndpoints.LerFiltro`). Mandar `tipo=A&tipo=B` faria o
//     back ler só o primeiro e a tela mostrar a fila errada sem erro nenhum;
//   · `criar` SEMPRE força `tipo: "Custom"`. Os outros nove tipos nascem dos jobs, cada um com a
//     própria chave de dedupe; criar um deles pela tela furaria a trava que impede mensagem repetida
//     no WhatsApp do cliente (o backend recusa, mas o front não deve nem tentar).
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { lembretesApi, lembretesKeys } from "./lembretes";

interface Chamada {
    url: string;
    init: RequestInit | undefined;
}

let chamadas: Chamada[];

function responder(corpo: unknown = {}) {
    return Promise.resolve(
        new Response(JSON.stringify(corpo), { status: 200, headers: { "Content-Type": "application/json" } }),
    );
}

beforeEach(() => {
    chamadas = [];
    vi.stubGlobal("fetch", (url: string, init?: RequestInit) => {
        chamadas.push({ url: String(url), init });
        return responder({ items: [], total: 0, page: 1, pageSize: 20 });
    });
});

afterEach(() => vi.unstubAllGlobals());

// `Array.at` não está no `lib` do tsconfig; índice puro resolve igual.
const ultima = () => chamadas[chamadas.length - 1];

describe("lembretesApi.listar", () => {
    it("manda a fila de hoje por padrão, sem parâmetro sobrando", async () => {
        await lembretesApi.listar();

        expect(ultima().url).toBe("/api/lembretes");
    });

    it("junta tipo e status com vírgula, como o backend faz parse", async () => {
        await lembretesApi.listar({ tipo: ["MaintenanceDue", "Birthday"], status: ["Pending", "Snoozed"] });

        const url = ultima().url;
        expect(url).toContain("tipo=MaintenanceDue%2CBirthday");
        expect(url).toContain("status=Pending%2CSnoozed");
        // Nunca a chave repetida: o back leria só a primeira.
        expect(url.match(/tipo=/g)).toHaveLength(1);
    });

    it("passa data, cliente, veículo, OS, responsável, busca e paginação", async () => {
        await lembretesApi.listar({
            data: "atrasados",
            clienteId: "c-1",
            veiculoId: "v-1",
            osId: "o-1",
            responsavelId: "u-1",
            q: "óleo",
            page: 2,
            pageSize: 50,
        });

        const url = ultima().url;
        expect(url).toContain("data=atrasados");
        expect(url).toContain("clienteId=c-1");
        expect(url).toContain("veiculoId=v-1");
        expect(url).toContain("osId=o-1");
        expect(url).toContain("responsavelId=u-1");
        expect(url).toContain("page=2");
        expect(url).toContain("pageSize=50");
        expect(url).toContain("q=%C3%B3leo");
    });

    it("omite listas vazias e nulos", async () => {
        await lembretesApi.listar({ tipo: [], status: null, clienteId: null, q: undefined });

        expect(ultima().url).toBe("/api/lembretes");
    });
});

describe("lembretesApi.criar", () => {
    it("força o tipo Custom mesmo se quem chama mandar outro", async () => {
        await lembretesApi.criar({
            clienteId: "c-1",
            vencimento: "2026-12-20",
            canal: "WhatsApp",
            mensagem: "A peça chegou.",
            // @ts-expect-error de propósito: só "Custom" é aceito pelo tipo.
            tipo: "MaintenanceDue",
        });

        const corpo = JSON.parse(String(ultima().init?.body));
        expect(corpo.tipo).toBe("Custom");
        expect(corpo.clienteId).toBe("c-1");
        expect(corpo.vencimento).toBe("2026-12-20");
        expect(ultima().init?.method).toBe("POST");
    });
});

describe("ações da fila", () => {
    it("usa as rotas de API §13", async () => {
        await lembretesApi.enviar("l-1");
        expect(ultima().url).toBe("/api/lembretes/l-1/enviar");

        await lembretesApi.adiar("l-1", 3);
        expect(ultima().url).toBe("/api/lembretes/l-1/adiar");
        expect(JSON.parse(String(ultima().init?.body)).dias).toBe(3);

        await lembretesApi.concluir("l-1");
        expect(ultima().url).toBe("/api/lembretes/l-1/concluir");

        await lembretesApi.cancelar("l-1", "cliente resolveu fora");
        expect(ultima().url).toBe("/api/lembretes/l-1/cancelar");
        expect(JSON.parse(String(ultima().init?.body)).motivo).toBe("cliente resolveu fora");

        await lembretesApi.enviarLote(["l-1", "l-2"]);
        expect(ultima().url).toBe("/api/lembretes/enviar-lote");
        expect(JSON.parse(String(ultima().init?.body)).ids).toEqual(["l-1", "l-2"]);
    });
});

describe("lembretesKeys", () => {
    it("começa sempre por ['lembretes', tenantId] (CONTEXTO §5.2)", () => {
        expect(lembretesKeys.todas("t-1")).toEqual(["lembretes", "t-1"]);
        expect(lembretesKeys.lista("t-1", { data: "hoje" })).toEqual(["lembretes", "t-1", "lista", { data: "hoje" }]);
        expect(lembretesKeys.doCliente("t-1", "c-1")).toEqual(["lembretes", "t-1", "cliente", "c-1"]);
        expect(lembretesKeys.doVeiculo("t-1", "v-1")).toEqual(["lembretes", "t-1", "veiculo", "v-1"]);
    });

    it("sem empresa usa null, para o cache não vazar entre oficinas", () => {
        expect(lembretesKeys.todas(undefined)).toEqual(["lembretes", null]);
    });
});
