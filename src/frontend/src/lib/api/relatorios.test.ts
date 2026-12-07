// A camada de API dos relatórios tem dois contratos fáceis de quebrar sem ninguém perceber:
//
//   · as ROTAS. `/api/inicio` é um grupo separado de `/api/relatorios` (API §20). Um prefixo errado
//     devolve 404 e a tela mostra "não deu para carregar" sem dizer por quê.
//   · as CHAVES do TanStack Query, que precisam começar com `["relatorios", tenantId]` (CONTEXTO
//     §5.2). Chave sem o tenant faz o cache de uma oficina aparecer na outra depois do login — o
//     tipo de defeito que ninguém vê em teste manual com um tenant só.
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { relatoriosApi, relatoriosKeys } from "./relatorios";

interface Chamada {
    url: string;
    init: RequestInit | undefined;
}

let chamadas: Chamada[];

beforeEach(() => {
    chamadas = [];
    vi.stubGlobal("fetch", (url: string, init?: RequestInit) => {
        chamadas.push({ url: String(url), init });
        return Promise.resolve(
            new Response(JSON.stringify({}), { status: 200, headers: { "Content-Type": "application/json" } }),
        );
    });
});

afterEach(() => vi.unstubAllGlobals());

const ultima = () => chamadas[chamadas.length - 1];

describe("rotas", () => {
    it("o Início é /api/inicio, e não /api/relatorios/inicio", async () => {
        await relatoriosApi.inicio();

        expect(ultima().url).toBe("/api/inicio");
    });

    it("cada cartão tem a sua rota em /api/relatorios", async () => {
        await relatoriosApi.faturamento();
        expect(ultima().url).toBe("/api/relatorios/faturamento");

        await relatoriosApi.os();
        expect(ultima().url).toBe("/api/relatorios/os");

        await relatoriosApi.mecanicos();
        expect(ultima().url).toBe("/api/relatorios/mecanicos");

        await relatoriosApi.clientes();
        expect(ultima().url).toBe("/api/relatorios/clientes");

        await relatoriosApi.catalogo();
        expect(ultima().url).toBe("/api/relatorios/catalogo");

        await relatoriosApi.radar();
        expect(ultima().url).toBe("/api/relatorios/radar");

        await relatoriosApi.financeiro();
        expect(ultima().url).toBe("/api/relatorios/financeiro");

        await relatoriosApi.estoque();
        expect(ultima().url).toBe("/api/relatorios/estoque");

        await relatoriosApi.disponiveis();
        expect(ultima().url).toBe("/api/relatorios/disponiveis");
    });

    it("o período vai como de/ate/agrupar na query, sem parâmetro vazio sobrando", async () => {
        await relatoriosApi.faturamento({ de: "2026-12-01", ate: "2026-12-07", agrupar: "semana" });

        expect(ultima().url).toBe("/api/relatorios/faturamento?de=2026-12-01&ate=2026-12-07&agrupar=semana");
    });

    it("sem filtro nenhum a rota vai limpa (o servidor aplica o padrão de 30 dias)", async () => {
        await relatoriosApi.os();

        expect(ultima().url).toBe("/api/relatorios/os");
    });

    it("o CSV usa a MESMA chave de cartão e os MESMOS filtros", async () => {
        await relatoriosApi.csv("faturamento", { de: "2026-12-01", ate: "2026-12-07", agrupar: "dia" });

        expect(ultima().url).toBe("/api/relatorios/faturamento/csv?de=2026-12-01&ate=2026-12-07&agrupar=dia");
    });

    it("enviar resumo agora é POST com o tipo no corpo, e o padrão é o diário", async () => {
        await relatoriosApi.enviarResumoAgora();

        expect(ultima().url).toBe("/api/relatorios/resumos/enviar-agora");
        expect(ultima().init?.method).toBe("POST");
        expect(JSON.parse(String(ultima().init?.body))).toEqual({ tipo: "diario" });

        await relatoriosApi.enviarResumoAgora("semanal");
        expect(JSON.parse(String(ultima().init?.body))).toEqual({ tipo: "semanal" });
    });

    it("o histórico de resumos aceita limite", async () => {
        await relatoriosApi.resumos(10);

        expect(ultima().url).toBe("/api/relatorios/resumos?limite=10");
    });
});

describe("chaves de cache", () => {
    it("toda chave começa com relatorios + tenant (CONTEXTO §5.2)", () => {
        const chaves = [
            relatoriosKeys.raiz("t1"),
            relatoriosKeys.inicio("t1"),
            relatoriosKeys.disponiveis("t1"),
            relatoriosKeys.cartao("t1", "faturamento", {}),
            relatoriosKeys.resumos("t1"),
        ];

        for (const chave of chaves) {
            expect(chave[0]).toBe("relatorios");
            expect(chave[1]).toBe("t1");
        }
    });

    it("tenant ausente vira null explícito, e não undefined (que o Query descartaria)", () => {
        expect(relatoriosKeys.inicio(undefined)[1]).toBeNull();
        expect(relatoriosKeys.inicio(null)[1]).toBeNull();
    });

    it("oficinas diferentes nunca compartilham cache", () => {
        expect(relatoriosKeys.inicio("t1")).not.toEqual(relatoriosKeys.inicio("t2"));
    });

    it("mudar o período muda a chave do cartão", () => {
        const a = relatoriosKeys.cartao("t1", "faturamento", { de: "2026-12-01", ate: "2026-12-07", agrupar: "dia" });
        const b = relatoriosKeys.cartao("t1", "faturamento", { de: "2026-11-01", ate: "2026-12-07", agrupar: "dia" });
        const c = relatoriosKeys.cartao("t1", "faturamento", { de: "2026-12-01", ate: "2026-12-07", agrupar: "mes" });

        expect(a).not.toEqual(b);
        expect(a).not.toEqual(c);
    });

    it("cartões diferentes não colidem", () => {
        expect(relatoriosKeys.cartao("t1", "os", {})).not.toEqual(relatoriosKeys.cartao("t1", "estoque", {}));
    });
});
