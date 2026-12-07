// A camada de API do estoque tem quatro coisas fáceis de quebrar sem ninguém perceber:
//
//   · `abaixoDoMinimo` só vai na query quando é VERDADEIRO. Mandar `abaixoDoMinimo=false` faria o
//     back ler `false` e filtrar do mesmo jeito que `true` em quem usa `LerBool`… não: filtraria
//     nada, mas poluiria a URL e o cache do TanStack Query com duas chaves para a mesma lista.
//   · as três ações de pedido de peça são POST em `/estoque/pedidos-peca/{id}/{acao}` e NÃO um PATCH
//     de status. É o servidor que chama o módulo `execucao` para mudar `PartRequest.Status` e aplicar
//     T25; um PATCH daqui pularia a transição e deixaria a OS parada em "aguardando peças" para
//     sempre, sem erro aparecendo.
//   · `receber` manda `quantidadeRecebida` POR ITEM, com `custoUnitario` opcional. O custo da NOTA é
//     o que entra no custo médio ponderado da peça: perder esse campo no caminho contamina preço e
//     comissão por meses.
//   · as chaves de cache começam SEMPRE com ["estoque", tenantId] (CONTEXTO §5.2), senão
//     `invalidateQueries` do módulo não derruba nada e a tela fica com saldo velho depois de
//     movimentar.
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { estoqueApi, estoqueKeys } from "./estoque";

interface Chamada {
    url: string;
    metodo: string;
    corpo: unknown;
}

let chamadas: Chamada[];

function ler(init: RequestInit | undefined): unknown {
    if (typeof init?.body !== "string") return undefined;
    return JSON.parse(init.body);
}

beforeEach(() => {
    chamadas = [];
    vi.stubGlobal("fetch", (url: string, init?: RequestInit) => {
        chamadas.push({ url: String(url), metodo: init?.method ?? "GET", corpo: ler(init) });
        return Promise.resolve(
            new Response(JSON.stringify({ items: [], total: 0, page: 1, pageSize: 20 }), {
                status: 200,
                headers: { "Content-Type": "application/json" },
            }),
        );
    });
});

afterEach(() => vi.unstubAllGlobals());

const ultima = () => chamadas[chamadas.length - 1];

describe("estoqueApi — saldos e movimentos", () => {
    it("monta /estoque/saldos sem query quando não há filtro", async () => {
        await estoqueApi.saldos();
        expect(ultima().url).toBe("/api/estoque/saldos");
    });

    it("manda abaixoDoMinimo só quando é verdadeiro", async () => {
        await estoqueApi.saldos({ abaixoDoMinimo: true });
        expect(ultima().url).toContain("abaixoDoMinimo=true");

        await estoqueApi.saldos({ abaixoDoMinimo: false });
        expect(ultima().url).not.toContain("abaixoDoMinimo");

        await estoqueApi.saldos({ abaixoDoMinimo: null });
        expect(ultima().url).not.toContain("abaixoDoMinimo");
    });

    it("passa busca e paginação", async () => {
        await estoqueApi.saldos({ q: "pastilha", page: 2, pageSize: 50 });
        const url = ultima().url;
        expect(url).toContain("q=pastilha");
        expect(url).toContain("page=2");
        expect(url).toContain("pageSize=50");
    });

    it("filtra movimentos por peça, tipo e período", async () => {
        await estoqueApi.movimentos({ pecaId: "p1", tipo: "In", de: "2026-12-01", ate: "2026-12-07", osId: "o1" });
        const url = ultima().url;
        expect(url).toContain("pecaId=p1");
        expect(url).toContain("tipo=In");
        expect(url).toContain("de=2026-12-01");
        expect(url).toContain("ate=2026-12-07");
        expect(url).toContain("osId=o1");
    });

    it("lança movimento manual por POST com motivo e custo", async () => {
        await estoqueApi.movimentar({ pecaId: "p1", tipo: "In", quantidade: 10, motivo: "Nota 123", custoUnitario: 28.9 });

        const c = ultima();
        expect(c.url).toBe("/api/estoque/movimentos");
        expect(c.metodo).toBe("POST");
        expect(c.corpo).toEqual({ pecaId: "p1", tipo: "In", quantidade: 10, motivo: "Nota 123", custoUnitario: 28.9 });
    });

    it("manda o inventário como lista de contagens", async () => {
        await estoqueApi.inventariar({ contagens: [{ pecaId: "p1", contado: 7 }], motivo: "Prateleira A" });

        const c = ultima();
        expect(c.url).toBe("/api/estoque/inventario");
        expect(c.metodo).toBe("POST");
        expect(c.corpo).toEqual({ contagens: [{ pecaId: "p1", contado: 7 }], motivo: "Prateleira A" });
    });

    it("reposição é GET sem parâmetro: o recorte é do servidor", async () => {
        await estoqueApi.reposicao();
        expect(ultima().url).toBe("/api/estoque/reposicao");
        expect(ultima().metodo).toBe("GET");
    });
});

describe("estoqueApi — pedidos de peça (a porta do módulo execucao)", () => {
    it("lê a fila com status e OS opcionais", async () => {
        await estoqueApi.pedidos();
        expect(ultima().url).toBe("/api/estoque/pedidos-peca");

        await estoqueApi.pedidos({ status: "Requested", osId: "o1" });
        expect(ultima().url).toContain("status=Requested");
        expect(ultima().url).toContain("osId=o1");
    });

    it("separar, entregar e cancelar são POST em rota de AÇÃO, nunca PATCH de status", async () => {
        // É o servidor que chama o `IPartRequestService` e aplica T25. Um PATCH de status daqui
        // deixaria a OS parada em "aguardando peças" para sempre, sem erro nenhum.
        await estoqueApi.separarPedido("r1");
        expect(ultima()).toMatchObject({ url: "/api/estoque/pedidos-peca/r1/separar", metodo: "POST" });

        await estoqueApi.entregarPedido("r1");
        expect(ultima()).toMatchObject({ url: "/api/estoque/pedidos-peca/r1/entregar", metodo: "POST" });

        await estoqueApi.cancelarPedido("r1", { nota: "Fornecedor sem a peça" });
        expect(ultima()).toMatchObject({ url: "/api/estoque/pedidos-peca/r1/cancelar", metodo: "POST" });
        expect(ultima().corpo).toEqual({ nota: "Fornecedor sem a peça" });
    });

    it("nenhuma rota do módulo mexe em /execucao/pedidos-peca", async () => {
        // O ciclo do pedido é do módulo `execucao`; o estoque fala com ele pelo SERVIDOR, não
        // chamando a rota dele por fora (que não aplicaria a reserva nem a baixa).
        await estoqueApi.separarPedido("r1");
        await estoqueApi.entregarPedido("r1");
        for (const c of chamadas) expect(c.url).not.toContain("/execucao/");
    });
});

describe("estoqueApi — compras", () => {
    it("lista com situação, fornecedor, OS e busca", async () => {
        await estoqueApi.compras({ status: "Sent", fornecedorId: "f1", osId: "o1", q: "7" });
        const url = ultima().url;
        expect(url).toContain("status=Sent");
        expect(url).toContain("fornecedorId=f1");
        expect(url).toContain("osId=o1");
        expect(url).toContain("q=7");
    });

    it("cria por POST e edita por PUT no mesmo corpo", async () => {
        const dados = {
            fornecedorId: "f1",
            previsao: "2026-12-09",
            osId: null,
            observacoes: null,
            itens: [{ pecaId: "p1", descricao: null, quantidade: 4, custoUnitario: 86, partRequestId: "r1" }],
        };

        await estoqueApi.criarCompra(dados);
        expect(ultima()).toMatchObject({ url: "/api/estoque/compras", metodo: "POST" });
        expect(ultima().corpo).toEqual(dados);

        await estoqueApi.atualizarCompra("c1", dados);
        expect(ultima()).toMatchObject({ url: "/api/estoque/compras/c1", metodo: "PUT" });
    });

    it("enviar e cancelar são POST nas rotas de ação", async () => {
        await estoqueApi.enviarCompra("c1");
        expect(ultima()).toMatchObject({ url: "/api/estoque/compras/c1/enviar", metodo: "POST" });

        await estoqueApi.cancelarCompra("c1", "Achei mais barato");
        expect(ultima()).toMatchObject({ url: "/api/estoque/compras/c1/cancelar", metodo: "POST" });
        expect(ultima().corpo).toEqual({ motivo: "Achei mais barato" });
    });

    it("receber manda quantidade e custo da NOTA por item", async () => {
        // O custo daqui é o que entra no custo médio ponderado da peça (EST-03).
        await estoqueApi.receberCompra("c1", {
            itens: [
                { itemId: "i1", quantidadeRecebida: 4, custoUnitario: 92.5 },
                { itemId: "i2", quantidadeRecebida: 2 },
            ],
            nota: "Nota 4567",
        });

        const c = ultima();
        expect(c.url).toBe("/api/estoque/compras/c1/receber");
        expect(c.metodo).toBe("POST");
        expect(c.corpo).toEqual({
            itens: [
                { itemId: "i1", quantidadeRecebida: 4, custoUnitario: 92.5 },
                { itemId: "i2", quantidadeRecebida: 2 },
            ],
            nota: "Nota 4567",
        });
    });
});

describe("estoqueApi — fornecedores não têm cliente aqui", () => {
    it("o módulo não expõe rota de fornecedor", () => {
        // A rota `/api/estoque/fornecedores` existe no servidor (API §17) e só delega ao catálogo,
        // mas no front o seletor é o `SupplierComboBox` (que consulta `catalogoApi`) e a aba é um
        // atalho para `/catalogo?aba=fornecedores`. Dois clientes para a mesma lista divergiriam.
        expect(Object.keys(estoqueApi)).not.toContain("fornecedores");
        expect(Object.keys(estoqueApi).some((k) => k.toLowerCase().includes("fornecedor"))).toBe(false);
    });
});

describe("estoqueKeys — chaves de cache (CONTEXTO §5.2)", () => {
    it("toda chave começa com ['estoque', tenantId]", () => {
        const t = "tenant-1";
        const chaves = [
            estoqueKeys.todas(t),
            estoqueKeys.saldos(t, {}),
            estoqueKeys.movimentos(t, {}),
            estoqueKeys.pedidos(t, {}),
            estoqueKeys.reposicao(t),
            estoqueKeys.compras(t, {}),
            estoqueKeys.compra(t, "c1"),
        ];
        for (const chave of chaves) {
            expect(chave[0]).toBe("estoque");
            expect(chave[1]).toBe(t);
        }
    });

    it("tenant ausente vira null, não undefined", () => {
        // `undefined` desaparece no hash do TanStack Query e duas chaves diferentes colidiriam.
        expect(estoqueKeys.todas(undefined)[1]).toBeNull();
        expect(estoqueKeys.saldos(null, {})[1]).toBeNull();
    });

    it("todas() é prefixo de todas as outras: invalidar o módulo derruba tudo", () => {
        const t = "tenant-1";
        const prefixo = estoqueKeys.todas(t);
        const outras = [
            estoqueKeys.saldos(t, {}),
            estoqueKeys.movimentos(t, {}),
            estoqueKeys.pedidos(t, {}),
            estoqueKeys.reposicao(t),
            estoqueKeys.compras(t, {}),
            estoqueKeys.compra(t, "c1"),
        ];
        for (const chave of outras) expect(chave.slice(0, prefixo.length)).toEqual([...prefixo]);
    });

    it("filtros diferentes dão chaves diferentes", () => {
        const t = "tenant-1";
        expect(estoqueKeys.saldos(t, { abaixoDoMinimo: true })).not.toEqual(estoqueKeys.saldos(t, { abaixoDoMinimo: null }));
        expect(estoqueKeys.compras(t, { status: "Sent" })).not.toEqual(estoqueKeys.compras(t, { status: "Draft" }));
    });
});
