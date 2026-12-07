// TESTE DE RENDER DAS DUAS ABAS da tela de Níveis.
//
// Por que existe: nesta base uma tela já subiu EM BRANCO e nenhum teste pegou, porque os testes
// cobriam só rótulo e cliente de API — nada renderizava a página. Um `Select` do react-aria com
// `value` que não está nas `options`, um rótulo que virou `undefined` por colisão de nome no barril
// de labels, um `.map` em campo que veio `null`: tudo isso derruba a tela inteira sem erro de
// compilação e sem teste vermelho. Este arquivo RENDERIZA as duas abas e lê o HTML.
//
// Renderizador: `renderToStaticMarkup` de `react-dom/server`. O projeto não tem jsdom nem
// @testing-library (e `package.json` não é deste módulo para editar), então o render de servidor é o
// que dá para fazer sem tocar na fundação — e pega exatamente a classe de falha que importa: o
// componente que LANÇA ao montar.
//
// Além de não quebrar, o teste cobra da tela as DECISÕES do documento:
//   · Cliente+ aparece como marca à parte, com as palavras "não é um degrau" (NIVEIS §2);
//   · o degrau de ordem 1 é a base, sem editor de regra;
//   · a simulação é oferecida ANTES de salvar (§5.7);
//   · o benefício efetivo diz de onde veio (§2.4);
//   · a queda da equipe espera confirmação humana (§3.4);
//   · a métrica da equipe mostra a FAIXA saudável, não "quanto menor, melhor" (§3.2).
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { renderToStaticMarkup } from "react-dom/server";
import { MemoryRouter } from "react-router";
import { describe, expect, it, vi } from "vitest";
import { BENEFICIOS_VAZIOS, type ClienteConfig, EFEITOS_VAZIOS, type EquipeConfig, type QuedaPendente } from "@/lib/api/niveis";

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

const METRICAS_DO_CLIENTE = [
    { campo: "servicos12m", rotulo: "Serviços em 12 meses", tipo: "numero" as const, unidade: null, alvo: null, faixa: null },
    { campo: "valorGasto12m", rotulo: "Valor gasto em 12 meses", tipo: "dinheiro" as const, unidade: "R$", alvo: null, faixa: null },
    { campo: "aderenciaPreventiva", rotulo: "Aderência ao plano preventivo", tipo: "percentual" as const, unidade: "%", alvo: null, faixa: null },
    { campo: "inadimplente", rotulo: "Inadimplente", tipo: "booleano" as const, unidade: null, alvo: null, faixa: null },
    { campo: "cidade", rotulo: "Cidade", tipo: "texto" as const, unidade: null, alvo: null, faixa: null },
];

const CONFIG_CLIENTE: ClienteConfig = {
    ligado: true,
    degraus: [
        { id: "d1", nome: "Cliente", ordem: 1, cor: "cinza", regras: null, beneficios: { ...BENEFICIOS_VAZIOS }, ativo: true, clientes: 120, carenciaDias: 60 },
        {
            id: "d2",
            nome: "Cliente Prata",
            ordem: 2,
            cor: "cinza-azulado",
            regras: {
                modo: "e",
                condicoes: [
                    { campo: "servicos12m", op: ">=", valor: 3 },
                    { campo: "inadimplente", op: "=", valor: false },
                ],
            },
            beneficios: { ...BENEFICIOS_VAZIOS, descontoPercentual: 5, cortesias: ["Café"] },
            ativo: true,
            clientes: 30,
            carenciaDias: 60,
        },
        {
            id: "d3",
            nome: "Cliente Ouro",
            ordem: 3,
            cor: "ambar",
            regras: {
                modo: "e",
                condicoes: [
                    { campo: "servicos12m", op: ">=", valor: 6 },
                    { modo: "ou", condicoes: [{ campo: "aderenciaPreventiva", op: ">=", valor: 70 }] },
                ],
            },
            beneficios: { ...BENEFICIOS_VAZIOS, descontoPercentual: 10, garantiaDias: 30, pesoRadar: 2, cortesias: ["Café", "Lavagem"] },
            ativo: true,
            clientes: 8,
            carenciaDias: 60,
        },
    ],
    vip: {
        ligado: true,
        nome: "Cliente+",
        cor: "marca",
        automaticoLigado: false,
        regras: null,
        beneficios: { ...BENEFICIOS_VAZIOS, descontoPercentual: 15, garantiaKm: 2000, cortesias: ["Leva-e-traz"] },
        carenciaDias: 60,
        avisarCliente: false,
        clientes: 4,
    },
    metricas: METRICAS_DO_CLIENTE,
    calculadoEm: "2026-12-07T05:00:00.000Z",
};

const CONFIG_EQUIPE: EquipeConfig = {
    ligado: true,
    rankingPublico: false,
    niveis: [
        { id: "n1", nome: "Auxiliar", ordem: 1, cor: "cinza", requisitos: null, efeitos: { ...EFEITOS_VAZIOS }, ativo: true, pessoas: 2 },
        {
            id: "n2",
            nome: "Mecânico II",
            ordem: 2,
            cor: "azul",
            requisitos: { modo: "e", condicoes: [{ campo: "ordensConcluidas", op: ">=", valor: 20 }] },
            efeitos: { ...EFEITOS_VAZIOS, comissaoPercentual: 2, pesoNaAtribuicao: 20 },
            ativo: true,
            pessoas: 3,
        },
        {
            id: "n3",
            nome: "Especialista",
            ordem: 3,
            cor: "anil",
            requisitos: { modo: "e", condicoes: [{ campo: "retornoEmGarantia", op: "<=", valor: 2 }] },
            efeitos: { ...EFEITOS_VAZIOS, comissaoPercentual: 4, limiteDeDesconto: 10, podeMarcarProntoSemConferencia: true },
            ativo: true,
            pessoas: 1,
        },
    ],
    metricas: [
        { campo: "ordensConcluidas", rotulo: "Ordens concluídas", tipo: "numero" as const, unidade: null, alvo: 20, faixa: null },
        {
            campo: "aderenciaTempoPadrao",
            rotulo: "Aderência ao tempo padrão",
            tipo: "percentual" as const,
            unidade: "%",
            alvo: 100,
            faixa: { de: 85, ate: 115 },
        },
        { campo: "retornoEmGarantia", rotulo: "Retorno em garantia", tipo: "percentual" as const, unidade: "%", alvo: 0, faixa: null },
    ],
    calculadoEm: "2026-12-07T05:00:00.000Z",
};

const PENDENTES: QuedaPendente[] = [
    {
        userId: "u9",
        nome: "Ana Souza",
        de: { id: "n3", nome: "Especialista", cor: "anil", ordem: 3 },
        para: { id: "n2", nome: "Mecânico II", cor: "azul", ordem: 2 },
        motivo: "Retorno em garantia acima da faixa nos últimos 90 dias",
        sugeridaEm: "2026-12-05T08:00:00.000Z",
    },
];

/**
 * Cache já preenchido: com os dados na mão, o `useQuery` devolve o estado final no primeiro render e
 * o teste lê o conteúdo de verdade, em vez do skeleton. Sem rede e sem relógio.
 */
function clienteComDados(cliente: ClienteConfig = CONFIG_CLIENTE, equipe: EquipeConfig = CONFIG_EQUIPE, pendentes: QuedaPendente[] = PENDENTES) {
    const qc = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity } } });
    qc.setQueryData(["niveis", TENANT_ID, "cliente", "config"], cliente);
    qc.setQueryData(["niveis", TENANT_ID, "equipe", "config"], equipe);
    qc.setQueryData(["niveis", TENANT_ID, "equipe", "pendentes"], pendentes);
    return qc;
}

/**
 * Render com CACHE POR CHAVE. Cada render de servidor desta tela custa ~1,5 s, e a suíte roda um
 * worker por arquivo, com 60+ arquivos disputando a máquina. Sem cache, os quinze testes abaixo
 * renderizavam a mesma tela treze vezes, o arquivo passava dos 20 s — e fazia o teste de OUTRO
 * módulo estourar junto, por disputa de máquina. Flaky por TEMPO é o pior tipo: a pessoa olha o
 * nome do teste e vai procurar defeito no código da tela.
 *
 * A chave identifica o CENÁRIO (aba + dados). Cenário repetido reaproveita o HTML.
 */
const renderizados = new Map<string, Promise<string>>();

function renderizar(chave: string, aba: string, qc = clienteComDados()): Promise<string> {
    const existente = renderizados.get(chave);
    if (existente) return existente;

    const promessa = (async () => {
        const { default: NiveisPage } = await import("@/pages/niveis/index");
        return renderToStaticMarkup(
            <QueryClientProvider client={qc}>
                <MemoryRouter initialEntries={[`/configuracoes/niveis?aba=${aba}`]}>
                    <NiveisPage />
                </MemoryRouter>
            </QueryClientProvider>,
        );
    })();

    renderizados.set(chave, promessa);
    return promessa;
}

describe("/configuracoes/niveis · render das duas abas", () => {
    it("as duas abas renderizam sem lançar, com o cabeçalho e a trilha", async () => {
        for (const [aba, rotulo] of [
            ["cliente", "Cliente"],
            ["equipe", "Equipe"],
        ] as const) {
            const html = await renderizar(aba, aba);
            expect(html).toContain("Níveis");
            expect(html).toContain(rotulo);
            // Página em branco é o sintoma que este teste existe para pegar.
            expect(html.length).toBeGreaterThan(2000);
        }
    }, 20_000);

    it("aba sem reconhecer cai na do cliente em vez de renderizar nada", async () => {
        const html = await renderizar("aba-desconhecida", "inexistente");
        expect(html).toContain("A escada do cliente");
    });

    // ── Aba Cliente ──────────────────────────────────────────────────────

    it("a escada mostra os degraus, a contagem de clientes e o resumo da regra", async () => {
        const html = await renderizar("cliente", "cliente");

        expect(html).toContain("A escada do cliente");
        expect(html).toContain("Cliente Prata");
        expect(html).toContain("Cliente Ouro");
        // Resumo da regra do degrau fechado, em português e com o símbolo do operador.
        expect(html).toContain("Serviços em 12 meses ≥ 3");
        expect(html).toContain("Aderência ao plano preventivo ≥ 70");
        expect(html).toContain("3 de 8 degraus");
    });

    it("o degrau de ordem 1 é a BASE: todo mundo, sem regra e sem como sair", async () => {
        const html = await renderizar("cliente", "cliente");

        expect(html).toContain("Base");
        expect(html).toContain("todo mundo");
        expect(html).toContain("não pode sair da escada");
        // O cartão aberto é o da base: ele NÃO tem editor de regra.
        expect(html).not.toContain("Acrescentar condição");
    });

    it("Cliente+ aparece como MARCA À PARTE, e a tela diz que não é um degrau", async () => {
        const html = await renderizar("cliente", "cliente");

        expect(html).toContain("marca à parte, não é degrau");
        expect(html).toContain("não é um degrau");
        expect(html).toContain("Cliente+");
        // A regra do melhor-dos-dois está escrita na tela, não só no documento.
        expect(html).toContain("o melhor dos dois");
        expect(html).toContain("nunca a soma");
        // E o padrão do automático (desligado) é explicado onde a decisão é tomada.
        expect(html).toContain("Marcar automaticamente por uma condição");
        expect(html).toContain("A marca é posta na mão");
    });

    it("com o automático da marca ligado, a condição e a carência aparecem", async () => {
        const comAutomatico: ClienteConfig = {
            ...CONFIG_CLIENTE,
            vip: {
                ...CONFIG_CLIENTE.vip,
                automaticoLigado: true,
                regras: {
                    modo: "ou",
                    condicoes: [
                        { campo: "valorGasto12m", op: ">=", valor: 8000 },
                        { campo: "cidade", op: "contem", valor: "Fortaleza" },
                    ],
                },
            },
        };

        const html = await renderizar("vip-automatico", "cliente", clienteComDados(comAutomatico));

        expect(html).toContain("Condição para ganhar a marca");
        expect(html).toContain("Carência para perder a marca");
        // O editor de regra montado a partir do catálogo da API (e não de lista fixa no front).
        expect(html).toContain("Acrescentar condição");
        expect(html).toContain("Valor gasto em 12 meses");
        expect(html).toContain("Cidade");
        expect(html).toContain("Qualquer uma das condições");
        expect(html).toContain("60 dias");
    });

    it("o benefício efetivo diz DE ONDE veio (é o que explica o 15% em vez do 10%)", async () => {
        const html = await renderizar("cliente", "cliente");

        expect(html).toContain("Prévia: quem tem as duas marcas");
        expect(html).toContain("Desconto automático");
        expect(html).toContain("15%");
        // Os dois selos de fonte, lado a lado na lista.
        expect(html).toContain(">Cliente+</span>");
        expect(html).toContain(">Degrau</span>");
        // Cortesias são a união das duas listas.
        expect(html).toContain("Leva-e-traz");
        expect(html).toContain("Lavagem");
    });

    it("a simulação é oferecida ANTES de salvar, e diz que nada é gravado", async () => {
        const html = await renderizar("cliente", "cliente");

        expect(html).toContain("Simular antes de salvar");
        expect(html).toContain("Simular sem salvar");
        expect(html).toContain("Nada é gravado");
    });

    it("lado do cliente desligado avisa em vez de prometer o que não vale", async () => {
        const desligado: ClienteConfig = { ...CONFIG_CLIENTE, ligado: false };
        const html = await renderizar("cliente-desligado", "cliente", clienteComDados(desligado));

        expect(html).toContain("CustomerTiersEnabled");
        expect(html).toContain("nenhum selo, desconto");
    });

    it("marca desligada esconde os campos dela, mas não a explicação", async () => {
        const semVip: ClienteConfig = { ...CONFIG_CLIENTE, vip: { ...CONFIG_CLIENTE.vip, ligado: false } };
        const html = await renderizar("sem-marca", "cliente", clienteComDados(semVip));

        expect(html).toContain("marca à parte, não é degrau");
        expect(html).toContain("está desligada");
        expect(html).not.toContain("Como a oficina chama a marca");
        // Sem marca não há prévia de "quem tem as duas".
        expect(html).not.toContain("Prévia: quem tem as duas marcas");
    });

    // ── Aba Equipe ───────────────────────────────────────────────────────

    it("a aba Equipe mostra os níveis, o mural e o catálogo com a faixa saudável", async () => {
        const html = await renderizar("equipe", "equipe");

        expect(html).toContain("Níveis da equipe");
        expect(html).toContain("Mecânico II");
        expect(html).toContain("Especialista");
        expect(html).toContain("Entrada");

        expect(html).toContain("Mural da equipe");
        expect(html).toContain("cada um vê o próprio número");

        expect(html).toContain("O que o sistema mede");
        expect(html).toContain("Aderência ao tempo padrão");
        expect(html).toContain("Faixa saudável");
        expect(html).toContain("Alvo");
        expect(html).toContain("não corrida");
    });

    it("a queda da equipe espera confirmação humana, com motivo obrigatório", async () => {
        const html = await renderizar("equipe", "equipe");

        expect(html).toContain("Quedas esperando confirmação");
        expect(html).toContain("Ana Souza");
        expect(html).toContain("Retorno em garantia acima da faixa");
        expect(html).toContain("Confirmar queda");
        expect(html).toContain("Motivo (obrigatório)");
        // Não existe "aplicar todas": cair de nível é conversa, não lote.
        expect(html).not.toContain("Aplicar todas");
    });

    it("sem queda pendente a seção explica, em vez de ficar vazia", async () => {
        const html = await renderizar("equipe-sem-pendentes", "equipe", clienteComDados(CONFIG_CLIENTE, CONFIG_EQUIPE, []));
        expect(html).toContain("Nenhuma queda pendente");
    });

    it("lado da equipe desligado avisa, e o efeito que depende do financeiro é dito", async () => {
        const desligado: EquipeConfig = { ...CONFIG_EQUIPE, ligado: false };
        const html = await renderizar("equipe-desligada", "equipe", clienteComDados(CONFIG_CLIENTE, desligado));

        expect(html).toContain("TeamLevelsEnabled");
        // O módulo financeiro está desligado nos padrões do front: a comissão por nível avisa.
        expect(html).toContain("Precisa do módulo Financeiro ligado");
    });

    // ── Permissão ────────────────────────────────────────────────────────

    it("sem `niveis.editar` a tela explica em vez de abrir um formulário que o PUT recusaria", async () => {
        vi.resetModules();
        vi.doMock("@/lib/auth", () => ({
            useAuth: () => ({
                tenant: { id: TENANT_ID, nome: "Maré Auto", timezone: "America/Sao_Paulo", logoUrl: null, telefone: null },
                role: "Receptionist",
                isAuthenticated: true,
                isLoading: false,
                // Recepção vê o selo (`niveis.ver`), mas não mexe na régua.
                can: (chave: string) => chave === "niveis.ver",
                canAny: () => true,
                hasRole: () => true,
                permissoes: [],
                permissionFlags: {},
                setPermissionFlags: () => {},
            }),
        }));

        const html = await renderizar("sem-permissao", "cliente");
        expect(html).toContain("Você não mexe na régua dos níveis");
        expect(html).not.toContain("A escada do cliente");

        vi.doUnmock("@/lib/auth");
        vi.resetModules();
    });
});
