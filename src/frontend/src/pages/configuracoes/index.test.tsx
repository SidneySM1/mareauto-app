// TESTE DE RENDER DAS OITO ABAS.
//
// Por que existe: na onda passada a tela de Lembretes subiu EM BRANCO e nenhum teste pegou, porque
// os testes cobriam só rótulo e cliente de API — nada renderizava a página. Uma aba que lança (um
// `Checkbox` do react-aria sem `slot` dentro de `Table`, um rótulo que virou `undefined` por colisão
// de nome no barril de labels, um `.map` em campo que veio `null`) derruba a tela inteira sem erro
// de compilação e sem teste vermelho. Este arquivo renderiza AS OITO e lê o HTML.
//
// Renderizador: `renderToStaticMarkup` de `react-dom/server`. O projeto não tem jsdom nem
// @testing-library (e `package.json` não é deste módulo para editar), então o render de servidor é o
// que dá para fazer sem tocar na fundação — e pega exatamente a classe de falha que importa: o
// componente que LANÇA ao montar. Anotado para o integrador.
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { renderToStaticMarkup } from "react-dom/server";
import { MemoryRouter } from "react-router";
import { describe, expect, it, vi } from "vitest";
import type { ConfiguracoesCompletas } from "@/lib/api/configuracoes";
import { DEFAULT_MODULOS, DEFAULT_PARAMETROS } from "@/lib/api/types";
import { MODULE_LABELS } from "@/lib/labels/base";
import { CFG_ABAS, CFG_MODULOS, CFG_MODULO_DESCRICOES } from "@/lib/labels/configuracoes";
import ConfiguracoesPage from "@/pages/configuracoes/index";

const TENANT_ID = "11111111-1111-1111-1111-111111111111";

// `useAuth` exige o AuthProvider (que mexe em localStorage) e `notify` importa o sonner, que quer
// `document`. Os dois são da fundação e não são o que este teste está verificando.
vi.mock("@/lib/auth", () => ({
    useAuth: () => ({
        tenant: { id: TENANT_ID, nome: "Maré Auto", timezone: "America/Sao_Paulo", logoUrl: null, telefone: null },
        user: { id: "u1", nome: "Dona Maré", papel: "Owner", avatarUrl: null, cor: "#0e7490" },
        role: "Owner",
        isAuthenticated: true,
        isLoading: false,
        can: () => true,
        canAny: () => true,
        hasRole: () => true,
        permissoes: [],
        permissionFlags: {},
        setPermissionFlags: () => {},
    }),
}));

vi.mock("@/lib/notify", () => ({
    notify: { success: () => {}, warning: () => {}, error: () => {} },
}));

const CONFIG: ConfiguracoesCompletas = {
    oficina: {
        nome: "Maré Auto Centro Automotivo",
        nomeFantasia: "Maré Auto",
        cnpj: "11222333000181",
        telefone: "5585999990000",
        email: "contato@mareauto.com.br",
        logoUrl: null,
        timezone: "America/Sao_Paulo",
        slug: "mare",
        endereco: { logradouro: "Av. Beira Mar", numero: "100", complemento: null, bairro: "Meireles", cidade: "Fortaleza", uf: "CE", cep: "60165000" },
    },
    modulos: { ...DEFAULT_MODULOS },
    parametros: { ...DEFAULT_PARAMETROS },
    termos: { termoCheckIn: "Autorizo a {{oficina.nome}} a testar o veículo.", termoEntrega: "Recebi o veículo {{veiculo.placa}}." },
    chipsQueixa: ["Barulho", "Freio"],
    disponibilidade: { baias: true, checklists: true, manutencao: true },
    permissoes: { editar: true, modulos: true },
    variaveisDoTermo: ["{{oficina.nome}}", "{{veiculo.placa}}", "{{os.numero}}"],
};

const BAIAS = [
    { id: "b1", nome: "Rampa 1", tipo: "Lift" as const, tipoRotulo: "Rampa", ativa: true, ordem: 10 },
    { id: "b2", nome: "Alinhamento", tipo: "Alignment" as const, tipoRotulo: "Alinhamento", ativa: false, ordem: 20 },
];

const HORARIOS = [
    { diaSemana: 0, diaRotulo: "Domingo", fechado: true, abre: null, fecha: null, almocoInicio: null, almocoFim: null, minutosAbertos: 0 },
    {
        diaSemana: 1,
        diaRotulo: "Segunda",
        fechado: false,
        abre: "08:00",
        fecha: "18:00",
        almocoInicio: "12:00",
        almocoFim: "13:00",
        minutosAbertos: 540,
    },
];

const CHECKLISTS = [
    {
        id: "c1",
        nome: "Entrada",
        tipo: "CheckIn" as const,
        tipoRotulo: "Entrada",
        padrao: true,
        exigidoNoPronto: false,
        ativo: true,
        padraoDoSistema: true,
        ordem: 10,
        itens: [
            { id: "i1", rotulo: "Nível de óleo do motor", grupo: "Fluidos", ordem: 10, maintenanceTypeId: null, servicoSugeridoId: null, posicaoPneu: null },
            { id: "i2", rotulo: "Pneu dianteiro esquerdo", grupo: "Pneus", ordem: 20, maintenanceTypeId: null, servicoSugeridoId: null, posicaoPneu: "FL" },
        ],
    },
];

const TIPOS_DE_MANUTENCAO = [
    {
        id: "m1",
        codigo: "OilChange",
        nome: "Troca de óleo do motor",
        intervaloKm: 10000,
        intervaloMeses: 12,
        criticidade: "Engine" as const,
        criticidadeRotulo: "Motor",
        combustiveis: null,
        exigeCorreiaDentada: false,
        padrao: true,
        ativo: true,
        ordem: 10,
    },
];

/**
 * Cache já preenchido: com os dados na mão, o `useQuery` devolve o estado final no primeiro render e
 * o teste lê o conteúdo de verdade, em vez do skeleton. Sem rede e sem relógio.
 */
function clienteComDados() {
    const qc = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity } } });
    qc.setQueryData(["configuracoes", TENANT_ID], CONFIG);
    qc.setQueryData(["configuracoes", TENANT_ID, "baias"], BAIAS);
    qc.setQueryData(["configuracoes", TENANT_ID, "horarios"], HORARIOS);
    qc.setQueryData(["configuracoes", TENANT_ID, "checklists"], CHECKLISTS);
    qc.setQueryData(["manutencao", TENANT_ID, "tipos", null], TIPOS_DE_MANUTENCAO);
    return qc;
}

// Import ESTÁTICO de propósito. Já foi `await import()` dentro de `renderizar`, e isso deixava o
// arquivo INTERMITENTE: o teste falhou duas vezes nesta base, nas duas o `vitest` rodou logo depois
// de um `prettier --write` reescrever os arquivos, e o import frio de um módulo recém-gravado, sob
// carga, estoura o timeout de 5 s. Dinâmico não era necessário — o `vi.mock` acima é hoisted pelo
// vitest e vale para import estático também.
function renderizar(aba: string, config: ConfiguracoesCompletas = CONFIG) {
    const qc = clienteComDados();
    qc.setQueryData(["configuracoes", TENANT_ID], config);

    return renderToStaticMarkup(
        <QueryClientProvider client={qc}>
            <MemoryRouter initialEntries={[`/configuracoes?aba=${aba}`]}>
                <ConfiguracoesPage />
            </MemoryRouter>
        </QueryClientProvider>,
    );
}

describe("/configuracoes · render das oito abas", () => {
    it("tem oito abas declaradas, e as de TELAS §3.29 estão todas lá", () => {
        expect(CFG_ABAS).toHaveLength(8);
        expect(CFG_ABAS.map((a) => a.id)).toEqual(["oficina", "modulos", "parametros", "termos", "chips", "agenda", "checklists", "manutencao"]);
    });

    // 20 s, e não os 5 s padrão: renderizar a aba inteira custa ~8 s quando a suíte roda completa
    // (um worker por arquivo, 47 arquivos disputando a máquina), e ~1 s com o arquivo sozinho. O
    // teste passava isolado e falhava no conjunto — flaky por TEMPO, não por comportamento, que é o
    // pior tipo: a pessoa olha o nome do teste e vai procurar defeito no código da aba.
    it.each(CFG_ABAS.map((a) => [a.id, a.label] as const))(
        "a aba %s renderiza sem lançar",
        async (aba, label) => {
            const html = renderizar(aba);

            // O cabeçalho e a trilha de abas aparecem em todas.
            expect(html).toContain("Configurações");
            expect(html).toContain(label);
            // Página em branco é o sintoma que este teste existe para pegar.
            expect(html.length).toBeGreaterThan(2000);
        },
        20_000,
    );

    it("a aba Oficina mostra os dados da oficina", async () => {
        const html = renderizar("oficina");
        expect(html).toContain("Maré Auto Centro Automotivo");
        expect(html).toContain("Fortaleza");
        expect(html).toContain("Identificação");
        expect(html).toContain("Endereço");
    });

    it("a aba Módulos mostra os seis módulos, a descrição de cada um e o aviso de que nada é apagado", async () => {
        const html = renderizar("modulos");

        // Os nomes vêm de MODULE_LABELS (labels/base), não de uma segunda lista escrita aqui: é o
        // mesmo rótulo que o menu usa, e se ele mudar lá este teste acompanha.
        for (const modulo of CFG_MODULOS) {
            expect(html).toContain(MODULE_LABELS[modulo]);
            expect(html).toContain(CFG_MODULO_DESCRICOES[modulo]);
        }
        // Cada toggle PRECISA dizer o que passa a existir (o dono não sabe o que é "StockEnabled").
        expect(html).toContain("o pedido de peça passa a reservar e baixar do estoque");
        expect(html).toContain("Desligar um módulo não apaga nada");
    });

    it("a aba Atendimento mostra os sete grupos de parâmetro com valor", async () => {
        const html = renderizar("parametros");
        for (const grupo of [
            "Orçamento e garantia",
            "Check-in e pronto",
            "Valores e desconto",
            "Manutenção preventiva",
            "Janelas de mensagem",
            "Radar",
            "Operação e avisos",
        ]) {
            expect(html).toContain(grupo);
        }
        expect(html).toContain("Sugestões por dia");
        expect(html).toContain("08:00");
    });

    it("a aba Termos mostra os dois termos e as variáveis aceitas", async () => {
        const html = renderizar("termos");
        expect(html).toContain("Autorização de check-in");
        expect(html).toContain("Termo de entrega");
        expect(html).toContain("{{oficina.nome}}");
        expect(html).toContain("já assinadas");
    });

    it("a aba Chips mostra os chips gravados e o limite", async () => {
        const html = renderizar("chips");
        expect(html).toContain("Barulho");
        expect(html).toContain("Freio");
        expect(html).toContain("2 de 20 chips");
    });

    it("a aba Baias e horários mostra as baias e os dias da semana", async () => {
        const html = renderizar("agenda");
        expect(html).toContain("Rampa 1");
        expect(html).toContain("Alinhamento");
        expect(html).toContain("Fora da agenda"); // a baia inativa
        expect(html).toContain("Horário de funcionamento");
        expect(html).toContain("Segunda");
    });

    it("a aba Checklists mostra os modelos com a contagem de itens", async () => {
        const html = renderizar("checklists");
        expect(html).toContain("Modelos de checklist");
        expect(html).toContain("Entrada");
        expect(html).toContain("2 itens");
        expect(html).toContain("Sugerido na OS");
    });

    it("a aba Manutenção renderiza o painel do módulo manutenção", async () => {
        const html = renderizar("manutencao");
        expect(html).toContain("Intervalos de manutenção");
        expect(html).toContain("Troca de óleo do motor");
    });

    // ── Abas que dependem de módulo vizinho ──────────────────────────────

    it("aba de módulo ausente explica em vez de abrir em branco", async () => {
        const semVizinhos: ConfiguracoesCompletas = {
            ...CONFIG,
            disponibilidade: { baias: true, checklists: false, manutencao: false },
        };

        const checklists = renderizar("checklists", semVizinhos);
        expect(checklists).toContain("não está disponível");
        expect(checklists).toContain("módulo Pátio");

        const manutencao = renderizar("manutencao", semVizinhos);
        expect(manutencao).toContain("não está disponível");
        expect(manutencao).toContain("Manutenção preventiva");
    });

    it("aba sem permissão de salvar avisa em vez de esconder a tela", async () => {
        vi.resetModules();
        vi.doMock("@/lib/auth", () => ({
            useAuth: () => ({
                tenant: { id: TENANT_ID, nome: "Maré Auto", timezone: "America/Sao_Paulo", logoUrl: null, telefone: null },
                role: "Manager",
                isAuthenticated: true,
                isLoading: false,
                // Gerente: edita, mas não mexe em módulos (REQUISITOS §3).
                can: (chave: string) => chave !== "configuracoes.modulos",
                canAny: () => true,
                hasRole: () => true,
                permissoes: [],
                permissionFlags: {},
                setPermissionFlags: () => {},
            }),
        }));

        // Este teste é o ÚNICO que precisa de import dinâmico, e é por isso que ele existia em
        // `renderizar` — mas lá fora ele deixava os outros 18 intermitentes (ver o comentário de
        // `renderizar`). Aqui é necessário: o `doMock` acima só vale para um módulo carregado DEPOIS
        // dele, então a página tem de ser importada agora.
        const { default: PaginaComOutroPapel } = await import("@/pages/configuracoes/index");

        const html = renderToStaticMarkup(
            <QueryClientProvider client={clienteComDados()}>
                <MemoryRouter initialEntries={["/configuracoes?aba=modulos"]}>
                    <PaginaComOutroPapel />
                </MemoryRouter>
            </QueryClientProvider>,
        );
        expect(html).toContain("Só o dono mexe nos módulos");

        vi.doUnmock("@/lib/auth");
        vi.resetModules();
    });
});
