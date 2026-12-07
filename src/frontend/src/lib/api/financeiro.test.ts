// Contrato de rotas do módulo `financeiro` (API.md §18). O backend é escrito contra o MESMO
// documento, então uma rota digitada errado aqui é um 404 que só aparece em produção — este teste
// trava os caminhos, os verbos e a forma do corpo.
//
// As chaves do TanStack Query também são verificadas: ["financeiro", tenantId, …] é o que permite
// invalidar o módulo inteiro de uma vez depois de registrar um pagamento (e é o que faz o detalhe da
// OS e o painel do dia se atualizarem juntos).
import { beforeEach, describe, expect, it, vi } from "vitest";

const chamadas: { path: string; opts?: Record<string, unknown> }[] = [];

vi.mock("./client", () => ({
    request: (path: string, opts?: Record<string, unknown>) => {
        chamadas.push({ path, opts });
        return Promise.resolve({});
    },
}));

const { financeiroApi, financeiroKeys } = await import("./financeiro");

const OS = "11111111-1111-1111-1111-111111111111";
const PAGAMENTO = "22222222-2222-2222-2222-222222222222";
const PARCELA = "33333333-3333-3333-3333-333333333333";
const TENANT = "44444444-4444-4444-4444-444444444444";

function ultima() {
    return chamadas[chamadas.length - 1];
}

beforeEach(() => {
    chamadas.length = 0;
});

describe("rotas de API §18", () => {
    it("resumo do dia, com e sem data", async () => {
        await financeiroApi.resumo();
        expect(ultima().path).toBe("/financeiro/resumo");
        expect(ultima().opts?.query).toEqual({ data: undefined });

        await financeiroApi.resumo("2026-12-06");
        expect(ultima().opts?.query).toEqual({ data: "2026-12-06" });
    });

    it("financeiro de uma OS (a rota da aba e do passo Pagamento)", async () => {
        await financeiroApi.daOs(OS);
        expect(ultima().path).toBe(`/financeiro/os/${OS}`);
        expect(ultima().opts?.method).toBeUndefined();
    });

    it("registra pagamento com tipo, forma e valor", async () => {
        await financeiroApi.registrarPagamento(OS, { tipo: "Settlement", metodo: "Pix", valor: 189.9 });
        expect(ultima().path).toBe(`/financeiro/os/${OS}/pagamentos`);
        expect(ultima().opts?.method).toBe("POST");
        expect(ultima().opts?.body).toEqual({ tipo: "Settlement", metodo: "Pix", valor: 189.9 });
    });

    it("estorna com motivo", async () => {
        await financeiroApi.estornar(PAGAMENTO, "Cobrança em duplicidade");
        expect(ultima().path).toBe(`/financeiro/pagamentos/${PAGAMENTO}/estornar`);
        expect(ultima().opts?.method).toBe("POST");
        expect(ultima().opts?.body).toEqual({ motivo: "Cobrança em duplicidade" });
    });

    it("pagar depois aceita quantidade + primeiro vencimento", async () => {
        await financeiroApi.pagarDepois(OS, { quantidade: 3, primeiroVencimento: "2027-01-10", observacao: null });
        expect(ultima().path).toBe(`/financeiro/os/${OS}/pagar-depois`);
        expect(ultima().opts?.method).toBe("POST");
        expect(ultima().opts?.body).toEqual({ quantidade: 3, primeiroVencimento: "2027-01-10", observacao: null });
    });

    it("pagar depois aceita parcelas explícitas (forma de API §18)", async () => {
        await financeiroApi.pagarDepois(OS, { parcelas: [{ vencimento: "2027-01-10", valor: 300 }] });
        expect(ultima().opts?.body).toEqual({ parcelas: [{ vencimento: "2027-01-10", valor: 300 }] });
    });

    it("lista parcelas com status em lista separada por vírgula", async () => {
        await financeiroApi.listarParcelas({ status: ["Pending", "Overdue"], page: 2, pageSize: 20 });
        expect(ultima().path).toBe("/financeiro/receber");
        expect(ultima().opts?.query).toMatchObject({ status: "Pending,Overdue", page: 2, pageSize: 20 });
    });

    it("omite o status quando o filtro é Todas", async () => {
        await financeiroApi.listarParcelas({ status: null });
        expect((ultima().opts?.query as Record<string, unknown>).status).toBeUndefined();
    });

    it("quita, cobra e cancela parcela", async () => {
        await financeiroApi.quitar(PARCELA, { metodo: "Cash", valor: 100, rowVersion: 7 });
        expect(ultima().path).toBe(`/financeiro/receber/${PARCELA}/quitar`);
        expect(ultima().opts?.method).toBe("POST");
        expect(ultima().opts?.body).toEqual({ metodo: "Cash", valor: 100, rowVersion: 7 });

        await financeiroApi.cobrar(PARCELA);
        expect(ultima().path).toBe(`/financeiro/receber/${PARCELA}/cobrar`);
        expect(ultima().opts?.method).toBe("POST");

        await financeiroApi.cancelarParcela(PARCELA, "Acordo refeito", 7);
        expect(ultima().path).toBe(`/financeiro/receber/${PARCELA}/cancelar`);
        expect(ultima().opts?.body).toEqual({ motivo: "Acordo refeito", rowVersion: 7 });
    });

    it("comissões por período e por mecânico", async () => {
        await financeiroApi.comissoes("2026-12", "abc");
        expect(ultima().path).toBe("/financeiro/comissoes");
        expect(ultima().opts?.query).toEqual({ periodo: "2026-12", usuarioId: "abc" });

        await financeiroApi.fecharComissoes("2026-12", "Approved");
        expect(ultima().path).toBe("/financeiro/comissoes/fechar");
        expect(ultima().opts?.method).toBe("POST");
        expect(ultima().opts?.body).toEqual({ periodo: "2026-12", status: "Approved", usuarioId: undefined });
    });

    it("o recibo é uma URL para abrir em nova aba, não uma chamada", () => {
        expect(financeiroApi.reciboUrl(PAGAMENTO)).toBe(`/api/financeiro/recibo/${PAGAMENTO}`);
        expect(chamadas).toHaveLength(0);
    });
});

describe("chaves de cache", () => {
    it("começam sempre por ['financeiro', tenantId]", () => {
        expect(financeiroKeys.todas(TENANT)).toEqual(["financeiro", TENANT]);
        expect(financeiroKeys.os(TENANT, OS)).toEqual(["financeiro", TENANT, "os", OS]);
        expect(financeiroKeys.resumo(TENANT, "2026-12-06")).toEqual(["financeiro", TENANT, "resumo", "2026-12-06"]);
        expect(financeiroKeys.comissoes(TENANT, "2026-12", null)).toEqual(["financeiro", TENANT, "comissoes", "2026-12", null]);
    });

    it("sem tenant usa null, para não vazar cache entre oficinas", () => {
        expect(financeiroKeys.todas(undefined)).toEqual(["financeiro", null]);
        expect(financeiroKeys.os(null, OS)).toEqual(["financeiro", null, "os", OS]);
    });
});
