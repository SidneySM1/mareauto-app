// TESTE DE RENDER da lista de OS (TELAS §3.4, OS-06) na vista TABELA, com o selo de nível embutido
// (API §25).
//
// POR QUE A VISTA TABELA TEM TESTE PRÓPRIO: a linha do cliente é montada DUAS vezes nesta tela — no
// `OsCard` (celular e Kanban) e na célula da tabela do desktop. O card tem teste em
// `components/features/niveis/selo-nas-telas.test.tsx`; a célula só aparece com `?vista=tabela`, e é
// uma `Table` do react-aria — o componente que já derrubou uma tela em branco nesta base.
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { renderToStaticMarkup } from "react-dom/server";
import { MemoryRouter } from "react-router";
import { describe, expect, it, vi } from "vitest";
import type { OsFiltro } from "@/lib/api/os";
import { osKeys } from "@/lib/api/os";
import type { ClienteResumo, OsResumo, SeloDeNivel, VeiculoResumo } from "@/lib/api/types";

vi.setConfig({ testTimeout: 20_000 });

const TENANT_ID = "11111111-1111-1111-1111-111111111111";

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

const VEICULO: VeiculoResumo = {
    id: "v-1",
    placa: "ABC1D23",
    placaFormatada: "ABC-1D23",
    formatoPlaca: "Mercosul",
    marca: "Honda",
    modelo: "Civic Sed. LXL 1.8 Flex",
    familia: "Civic",
    anoModelo: 2008,
    cor: "Prata",
    kmAtual: 146900,
    imagemUrl: null,
    logoUrl: null,
    categoria: "Car",
};

function cliente(selo: SeloDeNivel | null): ClienteResumo {
    return {
        id: "c-1",
        nome: "Sidney Mota",
        telefone: "5585999990000",
        telefoneMascarado: "(85) 9****-0000",
        temWhatsApp: true,
        tipo: "Individual",
        selo,
    };
}

function resumo(selo: SeloDeNivel | null): OsResumo {
    return {
        id: "o-1",
        numero: 1234,
        status: "InProgress",
        statusRotulo: "Em execução",
        origem: "WalkIn",
        cliente: cliente(selo),
        veiculo: VEICULO,
        mecanico: null,
        prazo: null,
        atrasada: false,
        clienteAguardando: false,
        total: 1289.9,
        temOrcamentoPendente: false,
        atualizadoEm: "2026-12-06T14:03:00Z",
        prioridade: "Normal",
    };
}

/** O filtro EXATAMENTE como a página o monta na vista tabela, aba "abertas", sem filtro nenhum. */
const FILTRO: OsFiltro = {
    page: 1,
    pageSize: 20,
    sort: "-atualizadoEm",
    q: undefined,
    status: undefined,
    fechadas: undefined,
    mecanicoId: undefined,
    origem: undefined,
    clienteAguardando: undefined,
};

async function renderizar(selo: SeloDeNivel | null) {
    const { default: OsListaPage } = await import("@/pages/os/lista");
    const qc = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity } } });
    qc.setQueryData(osKeys.lista(TENANT_ID, FILTRO), { items: [resumo(selo)], total: 1, page: 1, pageSize: 20 });
    qc.setQueryData(osKeys.mecanicos(TENANT_ID), []);

    return renderToStaticMarkup(
        <QueryClientProvider client={qc}>
            <MemoryRouter initialEntries={["/os?vista=tabela"]}>
                <OsListaPage />
            </MemoryRouter>
        </QueryClientProvider>,
    );
}

describe("/os?vista=tabela · selo de nível na linha", () => {
    it("renderiza a lista com o selo no cliente, no card e na célula da tabela", async () => {
        const html = await renderizar(OURO_E_PARCEIRO);

        expect(html).toContain("Ordens de serviço");
        expect(html).toContain("#1234");
        expect(html).toContain("ABC-1D23");
        expect(html).toContain("Sidney Mota");
        // Página em branco é o sintoma que este teste existe para pegar.
        expect(html.length).toBeGreaterThan(2000);

        // Celular (OsCard) e desktop (célula) saem os dois no HTML do servidor: UM selo por
        // variação. Costurar só uma derruba a conta para 1.
        expect(html.match(/title="Nível 3: Cliente Ouro"/g)).toHaveLength(2);
        expect(html.match(/>Parceiro</g)).toHaveLength(2);
    });

    it("sem selo a linha fica igual — nada de nível na tela", async () => {
        const html = await renderizar(null);

        expect(html).toContain("#1234");
        expect(html).toContain("Sidney Mota");
        expect(html).toContain("ABC-1D23");
        expect(html).not.toContain("Cliente Ouro");
        expect(html).not.toContain("Parceiro");
        expect(html).not.toContain("Nível");
    });

    it("em 390 px a placa não é empurrada para fora: quem encurta é o nome", async () => {
        const html = await renderizar(OURO_E_PARCEIRO);

        expect(html).toContain("ABC-1D23");
        expect(html).toMatch(/min-w-0 flex-wrap/);
        expect(html).toMatch(/min-w-0 truncate[^"]*">Sidney Mota/);
    });
});
