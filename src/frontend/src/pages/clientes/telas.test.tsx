// TESTE DE RENDER das duas telas de `clientes` (TELAS §3.13 e §3.14), com foco no SELO DE NÍVEL
// embutido (API §25; NIVEIS §1.5).
//
// POR QUE RENDERIZAR A PÁGINA INTEIRA, e não só o card: a lista monta DUAS vezes a mesma linha —
// `CustomerCard` no celular e a célula da tabela no desktop. Testar só o card deixaria metade da
// tela sem cobertura, e foi exatamente numa tabela (react-aria `Table`) que um componente lançou ao
// montar nesta base e derrubou a tela em branco, sem erro de compilação.
//
// Renderizador: `renderToStaticMarkup`. Não há jsdom nem @testing-library aqui, então o desktop e o
// celular saem os DOIS no HTML (quem esconde é o CSS `hidden md:block`) — o que é ótimo para o
// teste: um render cobre as duas variações.
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { renderToStaticMarkup } from "react-dom/server";
import { MemoryRouter, Route, Routes } from "react-router";
import { describe, expect, it, vi } from "vitest";
import type { ClienteDetalhe, ClienteLista, ClientesFiltro } from "@/lib/api/clientes";
import { clientesKeys } from "@/lib/api/clientes";
import type { SeloDeNivel } from "@/lib/api/types";

// O PRIMEIRO render do arquivo paga a transformação dos módulos e custa alguns segundos; os
// seguintes, menos de um. 20 s em vez dos 5 s padrão evita o pior tipo de intermitência — a por
// TEMPO, que manda a pessoa procurar defeito na tela errada.
vi.setConfig({ testTimeout: 20_000 });

const TENANT_ID = "11111111-1111-1111-1111-111111111111";
const CLIENTE_ID = "c-1";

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

const OURO_E_PARCEIRO: SeloDeNivel = {
    degrau: { nome: "Cliente Ouro", cor: "amber", ordem: 3 },
    vip: true,
    vipNome: "Parceiro",
    vipCor: "purple",
};

/** O filtro EXATAMENTE como a página o monta: a chave de cache tem de casar, senão o `useQuery`
 *  não acha o dado semeado, a tela mostra o esqueleto e o teste passa vendo nada. */
const FILTRO_PADRAO: ClientesFiltro = {
    page: 1,
    pageSize: 20,
    q: undefined,
    tipo: undefined,
    semVisitaDesde: undefined,
    sort: "nome",
};

function linha(selo: SeloDeNivel | null): ClienteLista {
    return {
        id: CLIENTE_ID,
        nome: "Sidney Mota",
        nomeFantasia: null,
        tipo: "Individual",
        tipoRotulo: "Pessoa física",
        telefone: "5585999990000",
        telefoneMascarado: "(85) 9****-0000",
        temWhatsApp: true,
        documento: null,
        documentoFormatado: null,
        email: null,
        cidade: "Fortaleza",
        tags: null,
        ultimaVisita: "2026-06-01T12:00:00Z",
        consentimentos: { transacional: true, marketing: true },
        ativo: true,
        selo,
    };
}

function ficha(selo: SeloDeNivel | null): ClienteDetalhe {
    return {
        id: CLIENTE_ID,
        nome: "Sidney Mota",
        nomeFantasia: null,
        tipo: "Individual",
        tipoRotulo: "Pessoa física",
        telefone: "5585999990000",
        telefoneMascarado: "(85) 9****-0000",
        telefone2: null,
        temWhatsApp: true,
        documento: null,
        documentoFormatado: null,
        email: null,
        nascimento: null,
        endereco: { cep: null, logradouro: null, numero: null, complemento: null, bairro: null, cidade: "Fortaleza", uf: "CE" },
        observacoes: null,
        tags: null,
        origem: null,
        indicadoPorClienteId: null,
        canalPreferido: "WhatsApp",
        canalPreferidoRotulo: "WhatsApp",
        descontoPadrao: null,
        consentimentos: { transacional: true, marketing: true },
        ativo: true,
        criadoEm: "2024-01-10T12:00:00Z",
        atualizadoEm: null,
        contatos: [],
        historico: [],
        resumo: { osAbertas: 0, osTotal: 4, ultimaVisita: "2026-06-01T12:00:00Z", ticketMedio: null, npsMedio: null, saldoEmAberto: null, veiculos: 2 },
        linkOptOut: "https://app.local/p/optout/abc",
        selo,
    };
}

function novoClient() {
    return new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity } } });
}

async function renderizarLista(selo: SeloDeNivel | null) {
    const { default: ClientesListaPage } = await import("@/pages/clientes/lista");
    const qc = novoClient();
    qc.setQueryData(clientesKeys.lista(TENANT_ID, FILTRO_PADRAO), { items: [linha(selo)], total: 1, page: 1, pageSize: 20 });

    return renderToStaticMarkup(
        <QueryClientProvider client={qc}>
            <MemoryRouter initialEntries={["/clientes"]}>
                <ClientesListaPage />
            </MemoryRouter>
        </QueryClientProvider>,
    );
}

async function renderizarFicha(selo: SeloDeNivel | null) {
    const { default: ClienteFichaPage } = await import("@/pages/clientes/ficha");
    const qc = novoClient();
    qc.setQueryData(clientesKeys.ficha(TENANT_ID, CLIENTE_ID), ficha(selo));

    return renderToStaticMarkup(
        <QueryClientProvider client={qc}>
            <MemoryRouter initialEntries={[`/clientes/${CLIENTE_ID}`]}>
                <Routes>
                    <Route path="/clientes/:id" element={<ClienteFichaPage />} />
                </Routes>
            </MemoryRouter>
        </QueryClientProvider>,
    );
}

describe("/clientes · lista com o selo de nível", () => {
    it("renderiza a lista e mostra degrau e marca nas DUAS variações (card e tabela)", async () => {
        const html = await renderizarLista(OURO_E_PARCEIRO);

        expect(html).toContain("Clientes");
        expect(html).toContain("Sidney Mota");
        // Página em branco é o sintoma que este teste existe para pegar.
        expect(html.length).toBeGreaterThan(2000);

        // Card (celular) e célula da tabela (desktop) saem os dois no HTML do servidor: o selo
        // aparece DUAS vezes, uma por variação. Se alguém costurar só uma, a conta cai para 1.
        // A contagem é pelo `title` do degrau, que sai UMA vez por selo (o nome aparece duas, no
        // tooltip e no texto).
        expect(html.match(/title="Nível 3: Cliente Ouro"/g)).toHaveLength(2);
        expect(html.match(/>Parceiro</g)).toHaveLength(2);
    });

    it("sem selo no DTO a lista fica igual, sem buraco nem rótulo", async () => {
        const html = await renderizarLista(null);

        expect(html).toContain("Sidney Mota");
        expect(html).not.toContain("Cliente Ouro");
        expect(html).not.toContain("Parceiro");
        expect(html).not.toContain("Nível");
    });

    it("o nome do cliente continua truncável ao lado do selo (390 px)", async () => {
        const html = await renderizarLista(OURO_E_PARCEIRO);

        // `truncate` sem `min-w-0` no irmão flex não encurta nada — a armadilha clássica.
        expect(html).toMatch(/min-w-0 flex-wrap/);
        expect(html).toContain("truncate");
    });
});

describe("/clientes/:id · ficha com o selo de nível", () => {
    it("mostra o selo no cabeçalho, ao lado do nome", async () => {
        const html = await renderizarFicha(OURO_E_PARCEIRO);

        expect(html).toContain("Sidney Mota");
        expect(html).toContain("Cliente Ouro");
        // A oficina renomeou a marca: a ficha mostra o nome DELA, não "Cliente+" fixo no código.
        expect(html).toContain("Parceiro");
        // O selo vem depois do nome no cabeçalho, e antes do tipo do cliente.
        expect(html.indexOf("Sidney Mota")).toBeLessThan(html.indexOf("Cliente Ouro"));
        expect(html.indexOf("Cliente Ouro")).toBeLessThan(html.indexOf("Pessoa física"));
    });

    it("sem selo a ficha não mostra nada de nível", async () => {
        const html = await renderizarFicha(null);

        expect(html).toContain("Sidney Mota");
        expect(html).toContain("Pessoa física");
        expect(html).not.toContain("Cliente Ouro");
        expect(html).not.toContain("Parceiro");
    });
});
