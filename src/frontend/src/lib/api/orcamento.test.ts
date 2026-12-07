// Contrato de rotas do módulo `orcamento` (API.md §8 e §8.1). O backend é escrito contra o MESMO
// documento, então uma rota digitada errado aqui é um 404 que só aparece em produção — este teste
// trava os caminhos e os verbos.
//
// As chaves do TanStack Query também são verificadas: ["orcamento", tenantId, …] é o que permite
// invalidar o módulo inteiro de uma vez depois de uma mutação.
import { beforeEach, describe, expect, it, vi } from "vitest";

const chamadas: { path: string; opts?: Record<string, unknown> }[] = [];

vi.mock("./client", () => ({
    request: (path: string, opts?: Record<string, unknown>) => {
        chamadas.push({ path, opts });
        return Promise.resolve({});
    },
}));

const { orcamentoApi, orcamentoKeys } = await import("./orcamento");

const OS = "11111111-1111-1111-1111-111111111111";
const ITEM = "22222222-2222-2222-2222-222222222222";
const TOKEN = "tok3n";

function ultima() {
    return chamadas[chamadas.length - 1];
}

beforeEach(() => {
    chamadas.length = 0;
});

describe("rotas internas (API §8)", () => {
    it("lê o orçamento vigente e uma versão específica", async () => {
        await orcamentoApi.obter(OS);
        expect(ultima().path).toBe(`/os/${OS}/orcamento`);
        expect(ultima().opts?.method).toBeUndefined();

        await orcamentoApi.obterVersao(OS, 2);
        expect(ultima().path).toBe(`/os/${OS}/orcamento/versoes/2`);
    });

    it("cria o orçamento e a estimativa", async () => {
        await orcamentoApi.criar(OS);
        expect(ultima().path).toBe(`/os/${OS}/orcamento`);
        expect(ultima().opts?.method).toBe("POST");
        expect(ultima().opts?.body).toEqual({ estimativa: false });

        await orcamentoApi.criar(OS, true);
        expect(ultima().opts?.body).toEqual({ estimativa: true });
    });

    it("insere, edita e remove item", async () => {
        await orcamentoApi.itens.adicionar(OS, { servicoId: "s1" });
        expect(ultima().path).toBe(`/os/${OS}/orcamento/itens`);
        expect(ultima().opts?.method).toBe("POST");

        await orcamentoApi.itens.atualizar(OS, ITEM, { quantidade: 2 });
        expect(ultima().path).toBe(`/os/${OS}/orcamento/itens/${ITEM}`);
        expect(ultima().opts?.method).toBe("PUT");

        await orcamentoApi.itens.remover(OS, ITEM, 7);
        expect(ultima().path).toBe(`/os/${OS}/orcamento/itens/${ITEM}`);
        expect(ultima().opts?.method).toBe("DELETE");
        // O DELETE não tem corpo: o rowVersion vai na query (API §0).
        expect(ultima().opts?.query).toEqual({ rowVersion: 7 });
    });

    it("marca o retorno do terceiro (ORC-06)", async () => {
        await orcamentoApi.itens.terceiroRetornou(OS, ITEM);
        expect(ultima().path).toBe(`/os/${OS}/orcamento/itens/${ITEM}/terceiro/retornou`);
        expect(ultima().opts?.method).toBe("POST");
    });

    it("aplica desconto com PUT (RN-13)", async () => {
        await orcamentoApi.desconto(OS, { tipo: "percentual", valor: 10 });
        expect(ultima().path).toBe(`/os/${OS}/orcamento/desconto`);
        expect(ultima().opts?.method).toBe("PUT");
        expect(ultima().opts?.body).toEqual({ tipo: "percentual", valor: 10 });
    });

    it("envia o orçamento, o round, a nova versão e a renovação", async () => {
        await orcamentoApi.enviar(OS, { validadeDias: 7 });
        expect(ultima().path).toBe(`/os/${OS}/orcamento/enviar`);

        await orcamentoApi.enviarRound(OS);
        expect(ultima().path).toBe(`/os/${OS}/orcamento/round/enviar`);

        await orcamentoApi.novaVersao(OS, 3);
        expect(ultima().path).toBe(`/os/${OS}/orcamento/nova-versao`);
        expect(ultima().opts?.body).toEqual({ rowVersion: 3 });

        await orcamentoApi.renovarValidade(OS, 15);
        expect(ultima().path).toBe(`/os/${OS}/orcamento/renovar-validade`);
        expect(ultima().opts?.body).toEqual({ dias: 15, rowVersion: undefined });
    });

    it("registra as decisões internas e a estimativa confirmada", async () => {
        await orcamentoApi.aprovacaoManual(OS, { decisoes: [], canal: "WhatsApp", nomeAprovador: "Sidney" });
        expect(ultima().path).toBe(`/os/${OS}/orcamento/aprovacao-manual`);

        await orcamentoApi.aprovarNoBalcao(OS, { decisoes: [], nome: "Sidney", aceiteTermo: true });
        expect(ultima().path).toBe(`/os/${OS}/orcamento/aprovar-no-balcao`);

        await orcamentoApi.confirmarEstimativa(OS);
        expect(ultima().path).toBe(`/os/${OS}/orcamento/estimativa/confirmar`);
    });

    it("pede as sugestões da IA (IA-02)", async () => {
        await orcamentoApi.sugerirItens(OS);
        expect(ultima().path).toBe(`/os/${OS}/orcamento/sugerir-itens`);
        expect(ultima().opts?.method).toBe("POST");
    });
});

describe("rotas públicas (API §8.1)", () => {
    it("lê, decide e pede atualização pelo token", async () => {
        await orcamentoApi.publico.obter(TOKEN);
        expect(ultima().path).toBe(`/public/os/${TOKEN}/orcamento`);

        await orcamentoApi.publico.decidir(TOKEN, { decisoes: [], nome: "Sidney", aceiteTermo: true });
        expect(ultima().path).toBe(`/public/os/${TOKEN}/orcamento/decidir`);
        expect(ultima().opts?.method).toBe("POST");

        await orcamentoApi.publico.pedirAtualizacao(TOKEN);
        expect(ultima().path).toBe(`/public/os/${TOKEN}/orcamento/pedir-atualizacao`);
    });
});

describe("chaves do TanStack Query", () => {
    it("começam por ['orcamento', tenantId]", () => {
        expect(orcamentoKeys.todos("t1")).toEqual(["orcamento", "t1"]);
        expect(orcamentoKeys.daOs("t1", OS)).toEqual(["orcamento", "t1", OS]);
        expect(orcamentoKeys.versao("t1", OS, 2)).toEqual(["orcamento", "t1", OS, "versao", 2]);
        expect(orcamentoKeys.sugestoes("t1", OS)).toEqual(["orcamento", "t1", OS, "sugestoes"]);
    });

    it("aceitam tenant ausente (antes do /me) sem virar undefined na chave", () => {
        expect(orcamentoKeys.daOs(undefined, OS)).toEqual(["orcamento", null, OS]);
        expect(orcamentoKeys.daOs(null, OS)).toEqual(["orcamento", null, OS]);
    });

    it("a chave pública não leva tenant (não há sessão)", () => {
        expect(orcamentoKeys.publico(TOKEN)).toEqual(["orcamento", "publico", TOKEN]);
    });
});
