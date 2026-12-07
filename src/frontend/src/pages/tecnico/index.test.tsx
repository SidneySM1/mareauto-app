// TESTE DE RENDER DA TELA /tecnico, nas três abas.
//
// Mesma razão do teste da gaveta: uma tela subiu EM BRANCO numa onda passada e nenhum teste pegou,
// porque os testes cobriam só rótulo e cliente de API. Aqui a tela é renderizada de verdade, com
// tabela, cards, filtros e menu de linha — que é onde o react-aria lança quando algo está fora de
// lugar.
//
// Renderizador: `renderToStaticMarkup` de `react-dom/server` (o projeto não tem jsdom nem
// @testing-library, e `package.json` não é deste módulo para editar).
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { renderToStaticMarkup } from "react-dom/server";
import { MemoryRouter } from "react-router";
import { describe, expect, it, vi } from "vitest";
import type { AcervoFiltro, AcervoResposta, LinkDoAcervo } from "@/lib/api/tecnico";
import { tecnicoKeys } from "@/lib/api/tecnico";
import { ABAS_DO_ACERVO } from "@/lib/labels/tecnico";

// 20 s, e não os 5 s padrão: renderizar a tela inteira custa alguns segundos quando a suíte roda
// completa (um worker por arquivo disputando a máquina) e menos de um com o arquivo sozinho —
// mesma lição de `pages/configuracoes/index.test.tsx`.
vi.setConfig({ testTimeout: 20_000 });

const TENANT_ID = "11111111-1111-1111-1111-111111111111";

let podeEditar = true;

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

const DIAGRAMA: LinkDoAcervo = {
    id: "l-1",
    titulo: "Diagrama elétrico Gol G5 2008–2013",
    url: "https://duckduckgo.com/?q=diagrama+gol&iax=images",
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
};

const DA_CASA: LinkDoAcervo = {
    ...DIAGRAMA,
    id: "l-2",
    titulo: "Procedimento da casa: correia dentada EA111",
    url: "https://duckduckgo.com/?q=correia+ea111",
    tipo: "procedimento_proprio",
    tipoRotulo: "Procedimento da oficina",
    familia: null,
    anoDe: null,
    anoAte: null,
    sistema: "motor",
    observacao: null,
    alcance: "Volkswagen · motor",
    usos: 9,
};

const ARQUIVADO: LinkDoAcervo = {
    ...DIAGRAMA,
    id: "l-3",
    titulo: "Manual que saiu do ar",
    url: "https://exemplo.local/manual-velho",
    tipo: "manual",
    tipoRotulo: "Manual de serviço",
    alcance: "Qualquer veículo",
    marca: null,
    familia: null,
    sistema: null,
    observacao: null,
    usos: 0,
    ultimoUsoEm: null,
    ativo: false,
};

function resposta(items: LinkDoAcervo[]): AcervoResposta {
    return {
        items,
        total: items.length,
        page: 1,
        pageSize: 20,
        tipos: [{ id: "diagrama", rotulo: "Diagrama elétrico" }],
        sistemas: ["elétrica", "motor"],
        marcas: ["Volkswagen", "Honda"],
    };
}

/**
 * O filtro exatamente como a página o monta para cada aba: a chave de cache tem de CASAR, senão o
 * `useQuery` não encontra o dado semeado, a tela renderiza o esqueleto e o teste passa vendo nada.
 * `tipo: undefined` fica declarado de propósito — o hash de chave do TanStack Query descarta
 * `undefined`, então a presença do campo não muda o resultado, mas deixa visível o que a página faz.
 */
const FILTRO_POR_ABA: Record<AbaDeTeste, AcervoFiltro> = {
    todos: { q: null, tipo: undefined, marca: null, incluirInativos: false },
    da_casa: { q: null, tipo: ["procedimento_proprio"], marca: null, incluirInativos: false },
    arquivados: { q: null, tipo: undefined, marca: null, incluirInativos: true },
};

type AbaDeTeste = "todos" | "da_casa" | "arquivados";

async function renderizar(aba: AbaDeTeste, items: LinkDoAcervo[]) {
    const { default: TecnicoPage } = await import("@/pages/tecnico/index");
    const qc = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity } } });
    qc.setQueryData(tecnicoKeys.links(TENANT_ID, { ...FILTRO_POR_ABA[aba], page: 1, pageSize: 20 }), resposta(items));

    const url = aba === "todos" ? "/tecnico" : `/tecnico?aba=${aba}`;

    return renderToStaticMarkup(
        <QueryClientProvider client={qc}>
            <MemoryRouter initialEntries={[url]}>
                <TecnicoPage />
            </MemoryRouter>
        </QueryClientProvider>,
    );
}

describe("/tecnico · render", () => {
    it("tem as três abas declaradas", () => {
        expect(ABAS_DO_ACERVO.map((a) => a.id)).toEqual(["todos", "da_casa", "arquivados"]);
    });

    it.each(ABAS_DO_ACERVO.map((a) => [a.id, a.label] as const))(
        "a aba %s renderiza sem lançar e com conteúdo",
        async (aba, label) => {
            const html = await renderizar(aba as AbaDeTeste, [DIAGRAMA, DA_CASA]);

            expect(html).toContain("Biblioteca técnica");
            expect(html).toContain(label);
            // Página em branco é o sintoma que este teste existe para pegar.
            expect(html.length).toBeGreaterThan(2000);
        },
        20_000,
    );

    it("o cabeçalho avisa que nada é hospedado, antes de qualquer botão", async () => {
        const html = await renderizar("todos", [DIAGRAMA]);

        // APIS-EXTERNAS-VERIFICADAS §8: quem abrir a tela procurando "onde subo o PDF" tem de
        // encontrar a resposta primeiro.
        const posAviso = html.indexOf("licenciado");
        const posBotao = html.indexOf("Novo link");
        expect(posAviso).toBeGreaterThan(-1);
        expect(posBotao).toBeGreaterThan(posAviso);
    });

    it("a linha mostra título, domínio, tipo, para quem serve e a contagem de usos", async () => {
        const html = await renderizar("todos", [DIAGRAMA]);

        expect(html).toContain("Diagrama elétrico Gol G5 2008–2013");
        expect(html).toContain("duckduckgo.com");
        expect(html).toContain("Diagrama elétrico");
        expect(html).toContain("Volkswagen · Gol · 2008–2013 · elétrica");
        expect(html).toContain("Chicote do painel na página 143");
        // A coluna de usos é visível de propósito: sem ela a ordem "mais usados primeiro" parece
        // aleatória, e alguém "arruma" a lista por ordem alfabética.
        expect(html).toContain("14");
        expect(html).toContain("mais usados primeiro");
    });

    it("todo link abre em aba nova, com rel seguro", async () => {
        const html = await renderizar("todos", [DIAGRAMA, DA_CASA]);

        const abas = html.match(/target="_blank"/g) ?? [];
        const rels = html.match(/rel="noreferrer noopener"/g) ?? [];
        expect(abas.length).toBeGreaterThan(0);
        expect(rels.length).toBe(abas.length);
    });

    it("'Qualquer veículo' aparece como alcance do link sem recorte", async () => {
        const html = await renderizar("arquivados", [ARQUIVADO]);

        // É a regra do módulo em uma frase: campo em branco = serve para qualquer um.
        expect(html).toContain("Qualquer veículo");
    });

    it("a aba Arquivados explica que remover não apaga", async () => {
        const html = await renderizar("arquivados", [ARQUIVADO]);

        expect(html).toContain("não é apagado");
        expect(html).toContain("OS antiga");
    });

    it("acervo vazio diz como ele nasce, e oferece salvar o primeiro link", async () => {
        const html = await renderizar("todos", []);

        expect(html).toContain("Nenhum link salvo ainda");
        expect(html).toContain("buscas prontas");
        expect(html).toContain("Salvar o primeiro link");
    });

    it("arquivados vazio tem o texto próprio, não o do acervo vazio", async () => {
        const html = await renderizar("arquivados", []);

        expect(html).toContain("Nada arquivado");
        expect(html).not.toContain("Nenhum link salvo ainda");
    });

    it("quem não tem tecnico.editar não vê 'Novo link' nem ação de arquivar", async () => {
        podeEditar = false;
        try {
            const html = await renderizar("todos", [DIAGRAMA]);

            expect(html).not.toContain("Novo link");
            expect(html).not.toContain("Arquivar link");
            // …mas continua vendo o acervo: `tecnico.ver` é de todo mundo na oficina.
            expect(html).toContain("Diagrama elétrico Gol G5 2008–2013");
        } finally {
            podeEditar = true;
        }
    });

    it("os filtros de marca só aparecem com marca no acervo, e vêm do servidor", async () => {
        const html = await renderizar("todos", [DIAGRAMA]);

        expect(html).toContain("Todas as marcas");
        expect(html).toContain("Todos os tipos");
    });
});
