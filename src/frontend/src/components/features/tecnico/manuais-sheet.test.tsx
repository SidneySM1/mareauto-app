// TESTE DE RENDER DA GAVETA "Manuais e diagramas".
//
// Por que existe: numa onda passada uma tela subiu EM BRANCO e nenhum teste pegou, porque os testes
// cobriam só rótulo e cliente de API — nada renderizava a tela. Um componente que LANÇA ao montar
// (um `Checkbox` do react-aria sem `slot` dentro de `Table`, um rótulo que virou `undefined`, um
// `.map` em campo que veio `null`) derruba tudo sem erro de compilação e sem teste vermelho.
//
// Renderizador: `renderToStaticMarkup` de `react-dom/server`. O projeto não tem jsdom nem
// @testing-library (e `package.json` não é deste módulo para editar).
//
// O QUE É RENDERIZADO, E POR QUÊ NÃO É O `ManuaisSheet`: o `Drawer` usa `ModalOverlay` do
// react-aria, que renderiza por PORTAL e devolve `null` quando não há DOM (`useIsSSR` → o
// `portalContainer` fica nulo). Num render de servidor o conteúdo da gaveta não sairia, e o teste
// passaria sempre, vendo nada. Por isso o corpo é o `ManuaisPanel`, exportado: é ele que tem todo o
// risco, e é ele que este arquivo renderiza. O `ManuaisSheet` é verificado só contra LANÇAR, que é
// o que a casca ainda pode fazer de errado. Anotado para o integrador.
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { renderToStaticMarkup } from "react-dom/server";
import { MemoryRouter } from "react-router";
import { describe, expect, it, vi } from "vitest";
import type { AcervoResposta, BuscasResposta } from "@/lib/api/tecnico";
import { tecnicoKeys } from "@/lib/api/tecnico";

// 20 s, e não os 5 s padrão: o PRIMEIRO render do arquivo paga a transformação do módulo e custa
// ~7 s; os seguintes, menos de um. O teste passava isolado e estourava no conjunto — flaky por
// TEMPO, que é o pior tipo, porque a pessoa lê o nome do teste e vai procurar defeito na gaveta.
// (Mesma lição de `pages/configuracoes/index.test.tsx`.)
vi.setConfig({ testTimeout: 20_000 });

const TENANT_ID = "11111111-1111-1111-1111-111111111111";
const VEICULO_ID = "22222222-2222-2222-2222-222222222222";

let podeEditar = true;

// `useAuth` exige o AuthProvider (que mexe em localStorage) e `notify` importa o sonner, que quer
// `document`. Os dois são da fundação e não são o que este teste verifica.
vi.mock("@/lib/auth", () => ({
    useAuth: () => ({
        tenant: { id: TENANT_ID, nome: "Maré Auto", timezone: "America/Sao_Paulo", logoUrl: null, telefone: null },
        user: { id: "u1", nome: "Dona Maré", papel: "Owner", avatarUrl: null, cor: "#0e7490" },
        role: "Owner",
        isAuthenticated: true,
        isLoading: false,
        can: () => podeEditar,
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

const VEICULO = {
    marca: "Volkswagen",
    familia: "Gol",
    modelo: "GOL 1.6 MI TOTAL FLEX 8V 4P",
    ano: 2012,
    categoria: "Car" as const,
    placaFormatada: "ABC-1D23",
};

const BUSCAS: BuscasResposta = {
    veiculo: {
        marca: "Volkswagen",
        familia: "Gol",
        modelo: "GOL 1.6 MI TOTAL FLEX 8V 4P",
        ano: 2012,
        categoria: "Car",
        categoriaRotulo: "Carro",
    },
    sistemas: ["elétrica", "injeção eletrônica", "motor", "freios"],
    buscas: [
        {
            tipo: "diagrama",
            rotulo: "Diagrama elétrico",
            termo: "diagrama esquema elétrico Volkswagen Gol 2012",
            url: "https://duckduckgo.com/?q=diagrama&iax=images&ia=images",
        },
        {
            tipo: "vista_explodida",
            rotulo: "Vista explodida (peças)",
            termo: "catálogo de peças vista explodida Volkswagen Gol 2012",
            url: "https://duckduckgo.com/?q=explodida&iax=images&ia=images",
        },
        {
            tipo: "manual",
            rotulo: "Manual de serviço",
            termo: "manual de serviço reparo Volkswagen Gol 2012",
            url: "https://duckduckgo.com/?q=manual",
        },
        {
            tipo: "torque",
            rotulo: "Tabela de torque",
            termo: "tabela de torque Volkswagen Gol 2012",
            url: "https://duckduckgo.com/?q=torque",
        },
        {
            tipo: "video",
            rotulo: "Vídeo do procedimento",
            termo: "como fazer manutenção Volkswagen Gol 2012",
            url: "https://www.youtube.com/results?search_query=gol",
        },
    ],
    buscador: "DuckDuckGo",
    buscadores: [
        { id: "DuckDuckGo", rotulo: "DuckDuckGo" },
        { id: "Google", rotulo: "Google" },
        { id: "Bing", rotulo: "Bing" },
    ],
};

const SEM_VEICULO: BuscasResposta = {
    ...BUSCAS,
    veiculo: { marca: null, familia: null, modelo: null, ano: null, categoria: null, categoriaRotulo: null },
    buscas: [],
};

const LINKS: AcervoResposta = {
    items: [
        {
            id: "l-1",
            titulo: "Diagrama elétrico Gol G5 2008–2013",
            url: "https://duckduckgo.com/?q=diagrama+gol+g5&iax=images",
            tipo: "diagrama",
            tipoRotulo: "Diagrama elétrico",
            marca: "Volkswagen",
            familia: "Gol",
            anoDe: 2008,
            anoAte: 2013,
            categoria: null,
            categoriaRotulo: null,
            sistema: "elétrica",
            observacao: "Chicote do painel na página 143",
            alcance: "Volkswagen · Gol · 2008–2013 · elétrica",
            usos: 14,
            ultimoUsoEm: "2026-12-05T10:00:00Z",
            ativo: true,
            criadoEm: "2026-11-01T10:00:00Z",
        },
        {
            id: "l-2",
            titulo: "Tabela de torque de roda (todos)",
            url: "https://duckduckgo.com/?q=torque+roda",
            tipo: "torque",
            tipoRotulo: "Tabela de torque",
            marca: null,
            familia: null,
            anoDe: null,
            anoAte: null,
            categoria: null,
            categoriaRotulo: null,
            sistema: "chassi",
            observacao: null,
            alcance: "Qualquer veículo · chassi",
            usos: 23,
            ultimoUsoEm: "2026-12-06T10:00:00Z",
            ativo: true,
            criadoEm: "2026-10-01T10:00:00Z",
        },
    ],
    total: 2,
    page: 1,
    pageSize: 30,
    tipos: [{ id: "diagrama", rotulo: "Diagrama elétrico" }],
    sistemas: ["elétrica", "chassi"],
    marcas: ["Volkswagen"],
};

const VAZIO: AcervoResposta = { ...LINKS, items: [], total: 0 };

/** O recorte do veículo exatamente como o painel monta a chave de cache. */
const DO_VEICULO = {
    veiculoId: VEICULO_ID,
    marca: VEICULO.marca,
    familia: VEICULO.familia,
    modelo: VEICULO.modelo,
    ano: VEICULO.ano,
    categoria: VEICULO.categoria,
};

const SEM_NADA = { veiculoId: null, marca: null, familia: null, modelo: null, ano: null, categoria: null };

function cliente(buscas: BuscasResposta, links: AcervoResposta, recorte: Record<string, unknown> = DO_VEICULO) {
    const qc = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity } } });
    qc.setQueryData(tecnicoKeys.buscas(TENANT_ID, { ...recorte, sistema: null }), buscas);
    qc.setQueryData(tecnicoKeys.links(TENANT_ID, { ...recorte, sistema: null, pageSize: 30 }), links);
    return qc;
}

async function renderizarPainel(
    buscas: BuscasResposta = BUSCAS,
    links: AcervoResposta = LINKS,
    props: Record<string, unknown> = { veiculoId: VEICULO_ID, veiculo: VEICULO },
    recorte: Record<string, unknown> = DO_VEICULO,
) {
    const { ManuaisPanel } = await import("@/components/features/tecnico/manuais-sheet");

    return renderToStaticMarkup(
        <QueryClientProvider client={cliente(buscas, links, recorte)}>
            <MemoryRouter>
                <ManuaisPanel {...props} />
            </MemoryRouter>
        </QueryClientProvider>,
    );
}

describe("ManuaisPanel · render", () => {
    it("renderiza sem lançar e com conteúdo (página em branco é o que este teste pega)", async () => {
        const html = await renderizarPainel();

        expect(html.length).toBeGreaterThan(2000);
        expect(html).toContain("Qual sistema?");
        expect(html).toContain("Buscar agora");
        expect(html).toContain("Salvos para este veículo");
    });

    it("mostra as cinco buscas prontas, cada uma com o termo visível", async () => {
        const html = await renderizarPainel();

        for (const busca of BUSCAS.buscas) {
            expect(html).toContain(busca.rotulo);
            // O TERMO é o que explica por que esta busca acha e a digitada à mão não.
            expect(html).toContain(busca.termo);
        }
    });

    it("o diagrama aponta para a ABA DE IMAGENS e o vídeo para o YouTube", async () => {
        const html = await renderizarPainel();

        // É a razão de ser da feature (BuscasProntas): diagrama é imagem. A URL vem pronta do
        // servidor, e o que a tela não pode fazer é perdê-la no caminho.
        expect(html).toContain("ia=images");
        expect(html).toContain("youtube.com/results");
    });

    it("toda busca e todo link abrem em aba nova, com rel seguro", async () => {
        const html = await renderizarPainel();

        // `target="_blank"` sem `rel="noreferrer noopener"` dá à página aberta acesso a `window.opener`.
        const abas = html.match(/target="_blank"/g) ?? [];
        const rels = html.match(/rel="noreferrer noopener"/g) ?? [];
        expect(abas.length).toBeGreaterThanOrEqual(7);
        expect(rels.length).toBe(abas.length);
    });

    it("mostra os chips de sistema que vieram do servidor, mais 'Outro'", async () => {
        const html = await renderizarPainel();

        expect(html).toContain("Elétrica");
        expect(html).toContain("Injeção eletrônica");
        expect(html).toContain("Freios");
        expect(html).toContain("Outro");
    });

    it("mostra os links salvos com alcance, domínio, observação e contagem de usos", async () => {
        const html = await renderizarPainel();

        expect(html).toContain("Diagrama elétrico Gol G5 2008–2013");
        expect(html).toContain("Volkswagen · Gol · 2008–2013 · elétrica");
        expect(html).toContain("duckduckgo.com");
        expect(html).toContain("Chicote do painel na página 143");
        expect(html).toContain("Usado 14 vezes");
        expect(html).toContain("Usado 23 vezes");
    });

    it("avisa que nada é hospedado — é o que evita o dono tentar subir o PDF", async () => {
        const html = await renderizarPainel();

        expect(html).toContain("licenciado");
        expect(html).toContain("endereço");
    });

    it("sem marca e modelo não oferece busca: diz o que fazer em vez de um botão que devolve lixo", async () => {
        const html = await renderizarPainel(SEM_VEICULO, VAZIO, {}, SEM_NADA);

        expect(html).toContain("Sem marca e modelo");
        expect(html).not.toContain("Diagrama elétrico<");
    });

    it("sem nada salvo, o estado vazio diz como o acervo nasce", async () => {
        const html = await renderizarPainel(BUSCAS, VAZIO);

        expect(html).toContain("Nada salvo para este veículo");
        expect(html).toContain("salve o link");
    });

    it("quem não tem tecnico.editar não vê o botão de salvar", async () => {
        podeEditar = false;
        try {
            const html = await renderizarPainel();
            expect(html).not.toContain("Salvar um link");
            // …mas continua vendo e usando o acervo: `tecnico.ver` é de todo mundo na oficina.
            expect(html).toContain("Diagrama elétrico Gol G5 2008–2013");
        } finally {
            podeEditar = true;
        }
    });

    it("com tecnico.editar o botão de salvar aparece", async () => {
        const html = await renderizarPainel();
        expect(html).toContain("Salvar um link");
    });
});

describe("ManuaisSheet · casca", () => {
    it("não lança ao abrir (o conteúdo vai por portal e não sai no render de servidor)", async () => {
        const { ManuaisSheet } = await import("@/components/features/tecnico/manuais-sheet");

        expect(() =>
            renderToStaticMarkup(
                <QueryClientProvider client={cliente(BUSCAS, LINKS)}>
                    <MemoryRouter>
                        <ManuaisSheet isOpen onClose={() => {}} veiculoId={VEICULO_ID} veiculo={VEICULO} />
                    </MemoryRouter>
                </QueryClientProvider>,
            ),
        ).not.toThrow();
    });

    it("fechada não renderiza nada", async () => {
        const { ManuaisSheet } = await import("@/components/features/tecnico/manuais-sheet");

        const html = renderToStaticMarkup(
            <QueryClientProvider client={cliente(BUSCAS, LINKS)}>
                <MemoryRouter>
                    <ManuaisSheet isOpen={false} onClose={() => {}} veiculoId={VEICULO_ID} veiculo={VEICULO} />
                </MemoryRouter>
            </QueryClientProvider>,
        );

        expect(html).toBe("");
    });
});

describe("descreverVeiculo", () => {
    it("monta 'placa · marca família ano' para o cabeçalho da gaveta", async () => {
        const { descreverVeiculo } = await import("@/components/features/tecnico/manuais-sheet");

        expect(descreverVeiculo(VEICULO)).toBe("ABC-1D23 · Volkswagen Gol 2012");
    });

    it("cai no modelo quando não há família, e não mostra 'undefined' quando falta dado", async () => {
        const { descreverVeiculo } = await import("@/components/features/tecnico/manuais-sheet");

        expect(descreverVeiculo({ marca: "Yamaha", modelo: "FACTOR 150 UBS", ano: 2021 })).toBe("Yamaha FACTOR 150 UBS 2021");
        expect(descreverVeiculo({ marca: "Honda" })).toBe("Honda");
        expect(descreverVeiculo({})).toBeNull();
        expect(descreverVeiculo()).toBeNull();
    });
});
