import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import type { ReactNode } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { MemoryRouter } from "react-router";
import { describe, expect, it } from "vitest";
import type {
    CompraItem,
    ComprasResposta,
    MovimentoItem,
    PedidoDeEstoqueItem,
    ReposicaoItem,
    SaldoItem,
    SaldosResposta,
} from "@/lib/api/estoque";
import { estoqueKeys } from "@/lib/api/estoque";
import { AuthProvider } from "@/lib/auth";
import { dataDeEstoque } from "@/lib/labels/estoque";
import { SettingsProvider } from "@/lib/settings";
import ComprasPage from "@/pages/estoque/compras";
import EstoquePage from "@/pages/estoque/index";

// ── TESTE DE RENDER DAS PÁGINAS ────────────────────────────────────────────
//
// POR QUE ELE EXISTE: na onda passada a tela de Lembretes subia EM BRANCO e nenhum teste pegou —
// rótulos passavam, cliente de API passava, build passava, e a página lançava no primeiro render
// (foi o `Checkbox` do react-aria dentro de `Table` sem `slot`, que exige a prop e LANÇA sem ela).
// Um teste que monta a página de verdade é o único que acusa isso.
//
// Sem jsdom nem testing-library no projeto (não posso acrescentar dependência), o render é de
// SERVIDOR: `renderToStaticMarkup` executa a árvore inteira e PROPAGA qualquer exceção de render.
// É menos do que um teste de interação, e é exatamente o que falta: pega componente que lança, hook
// fora de provider, import circular que deixa função indefinida e `Record` sem a chave usada.
//
// ⚠️ O SEGUNDO BLOCO É O QUE IMPORTA. Com as consultas vazias, a página desenha ESQUELETO e a
// tabela nunca é montada — justamente onde vive o `Checkbox` que derrubou os Lembretes. Então o
// cache do TanStack Query é PRÉ-CARREGADO (`setQueryData` com as mesmas chaves que as telas usam) e
// o render passa pelo caminho COM DADOS: tabela, seleção em massa, menus de linha e selos.

function novoClient() {
    return new QueryClient({ defaultOptions: { queries: { retry: false } } });
}

function Casca({ children, rota = "/estoque", client }: { children: ReactNode; rota?: string; client: QueryClient }) {
    return (
        <MemoryRouter initialEntries={[rota]}>
            <QueryClientProvider client={client}>
                <AuthProvider>
                    <SettingsProvider>{children}</SettingsProvider>
                </AuthProvider>
            </QueryClientProvider>
        </MemoryRouter>
    );
}

const render = (children: ReactNode, rota?: string, client: QueryClient = novoClient()) =>
    renderToStaticMarkup(
        <Casca rota={rota} client={client}>
            {children}
        </Casca>,
    );

// ── Dados de teste ─────────────────────────────────────────────────────────
// Sem sessão, `tenant?.id` é `undefined` e as chaves do módulo caem em `null` — é o mesmo valor que
// `estoqueKeys.*` produz na tela, então o `setQueryData` casa.
const TENANT = null;

const saldo: SaldoItem = {
    pecaId: "0193a0d0-0000-7000-8000-000000000001",
    sku: "OL-5W30-1L",
    nome: "Óleo motor 5W-30 sintético",
    unidade: "L",
    saldo: 2,
    reservado: 1,
    disponivel: 1,
    minimo: 12,
    localizacao: "A1",
    custoMedio: 28.9,
    precoVenda: 54.9,
    abaixoDoMinimo: true,
    aComprar: 11,
    fornecedorPreferidoId: "0193a0d0-0000-7000-8000-0000000000f1",
    fornecedorPreferido: "Auto Peças Maré",
    ativa: true,
    saldoRotulo: "2 L",
};

const movimento: MovimentoItem = {
    id: "0193a0d0-0000-7000-8000-00000000000a",
    pecaId: saldo.pecaId,
    pecaNome: saldo.nome,
    pecaSku: saldo.sku,
    unidade: "L",
    tipo: "In",
    tipoRotulo: "Entrada",
    quantidade: 10,
    quantidadeAbsoluta: 10,
    quantidadeRotulo: "10 L",
    custoUnitario: 28.9,
    valor: 289,
    saldoDepois: 12,
    reservadoDepois: 0,
    osId: null,
    osNumero: null,
    compraId: null,
    compraNumero: 1,
    pedidoPecaId: null,
    motivo: "Compra #1 · Auto Peças Maré",
    atorId: null,
    atorNome: "Estoquista Teste",
    criadoEm: "2026-12-05T13:00:00Z",
};

const pedido: PedidoDeEstoqueItem = {
    id: "0193a0d0-0000-7000-8000-00000000000b",
    osId: "0193a0d0-0000-7000-8000-00000000000c",
    osNumero: 1234,
    pecaId: saldo.pecaId,
    pecaSku: saldo.sku,
    descricao: "Pastilha de freio dianteira Civic",
    quantidade: 1,
    quantidadeRotulo: "1 JG",
    urgencia: "Blocking",
    urgenciaRotulo: "Bloqueante",
    bloqueante: true,
    status: "Requested",
    statusRotulo: "Pedida",
    previsao: "2026-12-09",
    nota: null,
    veiculo: "Honda Civic",
    placa: "ABC-1D23",
    cliente: "Sidney Mota",
    solicitanteId: null,
    solicitanteNome: "Mecânico Teste",
    criadoEm: "2026-12-06T12:00:00Z",
    saldo: 2,
    disponivel: 1,
    reservado: 0,
    podeSeparar: true,
    podeEntregar: true,
    precisaComprar: false,
};

const reposicao: ReposicaoItem = {
    pecaId: saldo.pecaId,
    sku: saldo.sku,
    nome: saldo.nome,
    unidade: "L",
    saldo: 2,
    reservado: 1,
    disponivel: 1,
    minimo: 12,
    sugerido: 11,
    sugeridoRotulo: "11 L",
    pedidosAbertos: 1,
    emCompra: 4,
    temPedidoBloqueante: true,
    custoMedio: 28.9,
    custoEstimado: 317.9,
    fornecedorPreferidoId: saldo.fornecedorPreferidoId,
    fornecedorPreferido: "Auto Peças Maré",
};

const compra: CompraItem = {
    id: "0193a0d0-0000-7000-8000-00000000000d",
    numero: 7,
    fornecedorId: saldo.fornecedorPreferidoId!,
    fornecedor: "Auto Peças Maré",
    status: "Sent",
    statusRotulo: "Enviado",
    previsao: "2026-12-06",
    previsaoRotulo: "era para ter chegado ontem",
    atrasada: true,
    osId: null,
    osNumero: null,
    total: 1055.6,
    observacoes: null,
    recebidoPercent: 0,
    enviadaEm: "2026-12-03T10:00:00Z",
    recebidaEm: null,
    canceladaEm: null,
    motivoCancelamento: null,
    podeEditar: false,
    podeEnviar: false,
    podeReceber: true,
    podeCancelar: true,
    criadaEm: "2026-12-03T09:00:00Z",
    fornecedorTelefone: "5585999990001",
    fornecedorTemWhatsApp: true,
    itens: [
        {
            id: "0193a0d0-0000-7000-8000-00000000000e",
            pecaId: saldo.pecaId,
            pecaSku: saldo.sku,
            descricao: saldo.nome,
            unidade: "L",
            quantidade: 20,
            recebida: 0,
            pendente: 20,
            custoUnitario: 28.9,
            total: 578,
            recebido: false,
            pedidoPecaId: pedido.id,
        },
    ],
};

/** Pré-carrega o cache com as MESMAS chaves que as telas montam. */
function comDados(rota: string) {
    const client = novoClient();

    client.setQueryData(estoqueKeys.pedidos(TENANT, { status: null, pageSize: 50 }), {
        items: [pedido],
        total: 1,
        page: 1,
        pageSize: 50,
    });

    const saldos: SaldosResposta = {
        items: [saldo],
        total: 1,
        page: 1,
        pageSize: 20,
        resumo: { pecas: 10, abaixoDoMinimo: 2, valorEmEstoque: 2345.6, reservado: 1 },
    };
    client.setQueryData(estoqueKeys.saldos(TENANT, { abaixoDoMinimo: null, q: undefined, page: 1, pageSize: 20 }), saldos);
    client.setQueryData(estoqueKeys.saldos(TENANT, { abaixoDoMinimo: true, q: undefined, page: 1, pageSize: 20 }), saldos);

    client.setQueryData(
        estoqueKeys.movimentos(TENANT, { pecaId: null, tipo: null, de: dataDeEstoque(-30), page: 1, pageSize: 20 }),
        { items: [movimento], total: 1, page: 1, pageSize: 20 },
    );

    client.setQueryData(estoqueKeys.reposicao(TENANT), [reposicao]);

    const compras: ComprasResposta = {
        items: [compra],
        total: 1,
        page: 1,
        pageSize: 20,
        resumo: { abertas: 1, atrasadas: 1, totalAberto: 1055.6 },
    };
    client.setQueryData(estoqueKeys.compras(TENANT, { status: null, q: undefined, page: 1, pageSize: 20 }), compras);

    return { client, rota };
}

describe("pages/estoque — render com as consultas vazias (esqueleto)", () => {
    it("monta /estoque com o cabeçalho e as quatro abas", () => {
        const html = render(<EstoquePage />);

        expect(html).toContain("Estoque");
        expect(html).toContain("Pedidos de peça");
        expect(html).toContain("Saldos");
        expect(html).toContain("Movimentos");
        expect(html).toContain("Reposição");
        // A quinta "aba" é atalho de navegação para o catálogo, não tela nova (TELAS §3.19).
        expect(html).toContain("/catalogo?aba=fornecedores");
    });

    it("abre em Pedidos de peça quando a URL não diz a aba", () => {
        // TELAS §3.19: "390: pedidos primeiro, estoquista andando". Quem abre esta tela tem carro
        // esperando peça, não dúvida de saldo.
        expect(render(<EstoquePage />)).toContain("Situação do pedido de peça");
    });

    it.each(["saldos", "movimentos", "reposicao"])("monta /estoque?aba=%s sem lançar", (aba) => {
        const html = render(<EstoquePage />, `/estoque?aba=${aba}`);
        expect(html.length).toBeGreaterThan(0);
        expect(html).toContain("Estoque");
    });

    it("monta a aba Saldos já filtrada quando o sino manda abaixoDoMinimo=true", () => {
        // É o deep link do `stock.below_minimum` (EstoqueEventKeys.LinkDosSaldos).
        expect(render(<EstoquePage />, "/estoque?aba=saldos&abaixoDoMinimo=true")).toContain("Mostrando só o que falta");
    });

    it("monta a aba Movimentos com pecaId na URL (atalho de Histórico da linha de saldo)", () => {
        const html = render(<EstoquePage />, "/estoque?aba=movimentos&pecaId=0193a0d0-0000-7000-8000-000000000001");
        expect(html).toContain("Ver todas as peças");
    });

    it("monta /estoque/compras com o cabeçalho e os KPIs", () => {
        const html = render(<ComprasPage />, "/estoque/compras");

        expect(html).toContain("Compras");
        expect(html).toContain("Pedidos abertos");
        expect(html).toContain("Atrasados");
        expect(html).toContain("Comprometido");
    });
});

describe("pages/estoque — render COM dados (tabelas, seleção e menus)", () => {
    it("desenha a fila de pedidos com o destaque de carro parado e o menu da linha", () => {
        const { client, rota } = comDados("/estoque");
        const html = render(<EstoquePage />, rota, client);

        expect(html).toContain("Pastilha de freio dianteira Civic");
        expect(html).toContain("Carro parado");
        expect(html).toContain("#1234");
        // RowActions: duas ações na linha e o menu com rótulo da linha (CONTEXTO §5.4).
        expect(html).toContain("Separar");
        expect(html).toContain("Entregar");
        expect(html).toContain("Mais ações do pedido de Pastilha de freio dianteira Civic");
        // Cancelar é destrutiva: vive DENTRO do menu, e o menu do react-aria só renderiza os itens
        // quando abre. O que o render prova aqui é que a ação NÃO está na linha — se alguém tirar o
        // `destrutiva: true`, "Cancelar pedido" passa a aparecer como botão e este teste fica vermelho.
        expect(html).not.toContain("Cancelar pedido");
    });

    it("desenha a tabela de saldos com KPIs, tom do saldo e ações de linha", () => {
        const { client, rota } = comDados("/estoque?aba=saldos");
        const html = render(<EstoquePage />, rota, client);

        expect(html).toContain("Óleo motor 5W-30 sintético");
        expect(html).toContain("Valor em estoque");
        expect(html).toContain("Abaixo do mínimo");
        expect(html).toContain("Movimentar");
        expect(html).toContain("Mais ações da peça Óleo motor 5W-30 sintético");
    });

    it("desenha o extrato de movimentos com o saldo de cada momento", () => {
        const { client, rota } = comDados("/estoque?aba=movimentos");
        const html = render(<EstoquePage />, rota, client);

        expect(html).toContain("Entrada");
        expect(html).toContain("Saldo depois");
        expect(html).toContain("Compra #1");
    });

    it("desenha a reposição com a seleção em massa — Checkbox dentro de Table precisa de slot", () => {
        // ESTE é o caso que derrubou os Lembretes: Column e Cell do react-aria publicam um
        // CheckboxContext com o slot "selection", e um Checkbox dentro deles sem `slot={null}` LANÇA
        // "A slot prop is required" e deixa a página em branco. Com os dados no cache, a tabela é
        // montada de verdade e o render passa por todos os Checkbox.
        const { client, rota } = comDados("/estoque?aba=reposicao");
        const html = render(<EstoquePage />, rota, client);

        expect(html).toContain("Incluir todas as peças sugeridas no pedido de compra");
        expect(html).toContain("Incluir Óleo motor 5W-30 sintético no pedido de compra");
        // "A caminho" é a coluna que evita comprar duas vezes a mesma peça.
        expect(html).toContain("A caminho");
        expect(html).toContain("Carro parado");
    });

    it("desenha a lista de compras com o atraso e o menu da linha", () => {
        const { client, rota } = comDados("/estoque/compras");
        const html = render(<ComprasPage />, rota, client);

        expect(html).toContain("Auto Peças Maré");
        expect(html).toContain("#7");
        expect(html).toContain("era para ter chegado ontem");
        expect(html).toContain("Receber");
        expect(html).toContain("Mais ações do pedido #7");
        // Destrutiva fica no menu (fechado no render), nunca na linha — CONTEXTO §5.4.
        expect(html).not.toContain("Cancelar pedido");
        // Ligar e WhatsApp com o mesmo peso (ContactActions, CONTEXTO §5.4): é O que se faz com
        // pedido atrasado, e o link sai em E.164 — montar na mão erraria número sem o país.
        expect(html).toContain("Ligar para Auto Peças Maré");
        expect(html).toContain("tel:+5585999990001");
        expect(html).toContain("https://wa.me/5585999990001");
    });

    it("não deixa texto de rótulo indefinido escapar para a tela", () => {
        // `export *` no barril de rótulos: nome repetido em dois módulos não dá erro de compilação,
        // só deixa o valor INDEFINIDO em quem importa — e aí a tela mostra "undefined".
        for (const rota of ["/estoque", "/estoque?aba=saldos", "/estoque?aba=movimentos", "/estoque?aba=reposicao"]) {
            const { client } = comDados(rota);
            expect(render(<EstoquePage />, rota, client)).not.toContain("undefined");
        }
        const compras = comDados("/estoque/compras");
        expect(render(<ComprasPage />, compras.rota, compras.client)).not.toContain("undefined");
    });
});
