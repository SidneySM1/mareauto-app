// A camada de API da busca é mínima, mas tem duas coisas fáceis de quebrar sem ninguém perceber:
//   · a rota e o nome do parâmetro (`/api/busca?q=`): errar aqui dá 404/400 só em runtime;
//   · a chave do TanStack Query com o TENANT no 2º item — sem ele, trocar de oficina mostraria o
//     resultado da anterior (é a mesma convenção do `keepWithin` em `lib/query.ts`).
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { buscaApi, buscaKeys } from "./busca";

interface Chamada {
    url: string;
    init: RequestInit | undefined;
}

let chamadas: Chamada[];

const vazio = {
    q: "",
    tipoDetectado: "texto",
    acoes: [],
    os: [],
    veiculos: [],
    clientes: [],
};

beforeEach(() => {
    chamadas = [];
    vi.stubGlobal("fetch", (url: string, init?: RequestInit) => {
        chamadas.push({ url: String(url), init });
        return Promise.resolve(new Response(JSON.stringify(vazio), { status: 200, headers: { "Content-Type": "application/json" } }));
    });
});

afterEach(() => vi.unstubAllGlobals());

const ultima = () => chamadas[chamadas.length - 1];

describe("buscaApi.global", () => {
    it("chama GET /api/busca com o termo em `q`", async () => {
        await buscaApi.global("ABC1D23");

        expect(ultima().url).toBe("/api/busca?q=ABC1D23");
        expect(ultima().init?.method ?? "GET").toBe("GET");
    });

    it("escapa o que o usuário digitou (espaço, acento, cerquilha)", async () => {
        await buscaApi.global("#1234 josé");

        const url = ultima().url;
        expect(url.startsWith("/api/busca?q=")).toBe(true);
        expect(url).toContain("%231234");
        expect(url).toContain("jos%C3%A9");
    });

    it("repassa o AbortSignal (a paleta aborta a busca anterior a cada tecla)", async () => {
        const controller = new AbortController();
        await buscaApi.global("civic", controller.signal);

        expect(ultima().init?.signal).toBe(controller.signal);
    });

    it("devolve o corpo da API sem remontar nada", async () => {
        const r = await buscaApi.global("civic");

        expect(r).toEqual(vazio);
    });
});

describe("buscaKeys", () => {
    it("põe o tenant no 2º item da chave", () => {
        expect(buscaKeys.global("t-1", "civic")).toEqual(["busca", "t-1", "global", "civic"]);
        expect(buscaKeys.global("t-1", "civic")[1]).toBe("t-1");
    });

    it("tenants diferentes nunca compartilham cache", () => {
        expect(buscaKeys.global("t-1", "civic")).not.toEqual(buscaKeys.global("t-2", "civic"));
    });

    it("sem tenant usa um marcador fixo (nunca `undefined` na chave)", () => {
        expect(buscaKeys.global(null, "civic")).toEqual(["busca", "sem-tenant", "global", "civic"]);
        expect(buscaKeys.global(undefined, "civic")).toEqual(["busca", "sem-tenant", "global", "civic"]);
    });

    it("`todas` é o prefixo das chaves do módulo (para invalidar tudo de uma vez)", () => {
        expect(buscaKeys.global("t-1", "civic").slice(0, 1)).toEqual([...buscaKeys.todas]);
    });
});
