// A camada de API do Radar tem três coisas fáceis de quebrar em silêncio:
//   · `incluirPuladas` só vai na query quando é TRUE. Mandar `incluirPuladas=false` seria lido pelo
//     backend como string presente e, dependendo da leitura, devolveria só as puladas — ou seja, a
//     tela abriria mostrando exatamente o que a pessoa já descartou;
//   · filtro vazio não pode virar `?prioridade=&sinal=`: chave vazia é chave presente, e o back
//     tentaria casar com uma faixa inexistente;
//   · as chaves do TanStack Query precisam começar com `["radar", tenantId]`, senão a invalidação do
//     módulo (que usa esse prefixo) não limparia a fila depois de um Match — e o cartão que acabou de
//     virar OS continuaria no deck.
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { radarApi, radarKeys } from "./radar";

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
        return responder({ items: [] });
    });
});

afterEach(() => vi.unstubAllGlobals());

const ultima = () => chamadas[chamadas.length - 1];
const corpo = () => JSON.parse(String(ultima().init?.body ?? "{}"));

describe("radarApi.fila", () => {
    it("sem filtro chama a rota limpa", async () => {
        await radarApi.fila();
        expect(ultima().url).toBe("/api/radar/fila");
    });

    it("manda prioridade, sinal, cursor e limite", async () => {
        await radarApi.fila({ prioridade: "Critical", sinal: "oil_overdue", cursor: "abc", limite: 5 });

        const url = ultima().url;
        expect(url).toContain("prioridade=Critical");
        expect(url).toContain("sinal=oil_overdue");
        expect(url).toContain("cursor=abc");
        expect(url).toContain("limite=5");
    });

    it("só manda incluirPuladas quando é true", async () => {
        await radarApi.fila({ incluirPuladas: false });
        expect(ultima().url).not.toContain("incluirPuladas");

        await radarApi.fila({ incluirPuladas: true });
        expect(ultima().url).toContain("incluirPuladas=true");
    });

    it("não manda chave vazia quando o filtro é nulo", async () => {
        await radarApi.fila({ prioridade: null, sinal: null, cursor: null });
        expect(ultima().url).toBe("/api/radar/fila");
    });
});

describe("radarApi — rotas das decisões", () => {
    it("usa os caminhos de API §14", async () => {
        await radarApi.detalhe("s-1");
        expect(ultima().url).toBe("/api/radar/sugestoes/s-1");

        await radarApi.previa("s-1");
        expect(ultima().url).toBe("/api/radar/sugestoes/s-1/previa");

        await radarApi.pular("s-1");
        expect(ultima().url).toBe("/api/radar/sugestoes/s-1/pular");
        expect(ultima().init?.method).toBe("POST");

        await radarApi.desfazer("s-1");
        expect(ultima().url).toBe("/api/radar/sugestoes/s-1/desfazer");

        await radarApi.gerar();
        expect(ultima().url).toBe("/api/radar/gerar");

        await radarApi.alertasDeRegra();
        expect(ultima().url).toBe("/api/radar/regras/alertas");
    });

    it("adiar manda os dias no corpo", async () => {
        await radarApi.adiar("s-1", 30);

        expect(ultima().url).toBe("/api/radar/sugestoes/s-1/adiar");
        expect(corpo()).toEqual({ dias: 30 });
    });

    it("exibida manda o lote de vezes (e não uma chamada por cartão)", async () => {
        await radarApi.exibida("s-1", 3);

        expect(ultima().url).toBe("/api/radar/sugestoes/s-1/exibida");
        expect(corpo()).toEqual({ vezes: 3 });
    });

    it("não se aplica manda motivo, detalhe e registros declarados", async () => {
        await radarApi.naoSeAplica("s-1", {
            motivo: "DoneElsewhere",
            detalhe: "trocou no posto",
            registros: [{ tipoId: "t-1", data: "2026-10-01", km: 145000 }],
        });

        expect(ultima().url).toBe("/api/radar/sugestoes/s-1/nao-se-aplica");
        expect(corpo()).toEqual({
            motivo: "DoneElsewhere",
            detalhe: "trocou no posto",
            registros: [{ tipoId: "t-1", data: "2026-10-01", km: 145000 }],
        });
    });

    it("match manda a mensagem aprovada, os itens, a fila e o agendamento", async () => {
        await radarApi.match("s-1", {
            mensagem: "Oi Sidney, tudo bem?",
            servicoIds: ["srv-1"],
            filaPapel: "Sales",
            responsavelId: "u-1",
            enviarMensagem: true,
            agendamento: { data: "2026-12-09", hora: "09:00", minutos: 60 },
        });

        expect(ultima().url).toBe("/api/radar/sugestoes/s-1/match");
        const enviado = corpo();
        expect(enviado.mensagem).toBe("Oi Sidney, tudo bem?");
        expect(enviado.servicoIds).toEqual(["srv-1"]);
        expect(enviado.filaPapel).toBe("Sales");
        expect(enviado.enviarMensagem).toBe(true);
        expect(enviado.agendamento).toEqual({ data: "2026-12-09", hora: "09:00", minutos: 60 });
    });

    it("regenerar manda o tom e o texto atual (para não perder a edição numa falha)", async () => {
        await radarApi.regenerar("s-1", "curto", "Texto de agora");

        expect(ultima().url).toBe("/api/radar/sugestoes/s-1/regenerar");
        expect(corpo()).toEqual({ tom: "curto", mensagemAtual: "Texto de agora" });
    });

    it("métricas aceita o período e omite o que não veio", async () => {
        await radarApi.metricas("2026-11-01", "2026-11-30");
        expect(ultima().url).toBe("/api/radar/metricas?de=2026-11-01&ate=2026-11-30");

        await radarApi.metricas();
        expect(ultima().url).toBe("/api/radar/metricas");
    });
});

describe("radarKeys", () => {
    it("toda chave começa com o prefixo do módulo e o tenant", () => {
        const tenant = "t-1";

        expect(radarKeys.todas(tenant)).toEqual(["radar", tenant]);
        expect(radarKeys.fila(tenant, {})[0]).toBe("radar");
        expect(radarKeys.fila(tenant, {})[1]).toBe(tenant);
        expect(radarKeys.detalhe(tenant, "s-1")).toEqual(["radar", tenant, "sugestao", "s-1"]);
        expect(radarKeys.previa(tenant, "s-1")).toEqual(["radar", tenant, "previa", "s-1"]);
        expect(radarKeys.alertas(tenant)).toEqual(["radar", tenant, "regras"]);
    });

    it("sem tenant a chave usa null (e não `undefined`, que o cache trataria como chave diferente)", () => {
        expect(radarKeys.todas(undefined)).toEqual(["radar", null]);
        expect(radarKeys.metricas(null)).toEqual(["radar", null, "metricas", null, null]);
    });

    it("o filtro entra na chave da fila, para cada recorte ter o seu cache", () => {
        const comFiltro = radarKeys.fila("t-1", { prioridade: "Critical" });
        const sem = radarKeys.fila("t-1", {});

        expect(JSON.stringify(comFiltro)).not.toBe(JSON.stringify(sem));
    });
});
