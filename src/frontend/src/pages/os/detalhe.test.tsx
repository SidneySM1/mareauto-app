// TESTE DE RENDER do detalhe da OS (TELAS §3.6, OS-07), nas duas costuras que esta onda entregou:
//
//  1. o SELO DE NÍVEL no cabeçalho (API §25; NIVEIS §1.5) — com dado aparece, sem dado não;
//  2. o botão "Manuais e diagramas", que é a ÚNICA porta de entrada da biblioteca técnica a partir
//     da OS (API §26). Ele depende de `tecnico.ver`, que é de todo mundo na oficina — mas é
//     permissão, então o teste exerce os dois lados.
//
// Renderizador: `renderToStaticMarkup`. Não há jsdom nem @testing-library neste projeto, então a
// GAVETA em si não sai no HTML (o `Drawer` usa `ModalOverlay` do react-aria, que renderiza por
// portal e devolve `null` sem DOM). O que este arquivo garante é o que pode faltar de verdade: o
// botão que abre existe, está sob a permissão certa, e a tela monta sem lançar com a gaveta na
// árvore. O conteúdo da gaveta tem o teste dele em `components/features/tecnico/manuais-sheet.test.tsx`.
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { renderToStaticMarkup } from "react-dom/server";
import { MemoryRouter, Route, Routes } from "react-router";
import { describe, expect, it, vi } from "vitest";
import type { OsCompleta, OsDetalhe } from "@/lib/api/os";
import { osKeys } from "@/lib/api/os";
import type { ClienteResumo, SeloDeNivel, VeiculoResumo } from "@/lib/api/types";

vi.setConfig({ testTimeout: 20_000 });

const TENANT_ID = "11111111-1111-1111-1111-111111111111";
const OS_ID = "o-1";

/** Permissões negadas neste render (vazio = tudo liberado). Trocado por teste. */
let negadas: string[] = [];

vi.mock("@/lib/auth", () => ({
    useAuth: () => ({
        tenant: { id: TENANT_ID, nome: "Maré Auto", timezone: "America/Sao_Paulo", logoUrl: null, telefone: null },
        user: { id: "u1", nome: "Dona Maré", papel: "Owner", avatarUrl: null, cor: "#0e7490" },
        role: "Owner",
        isAuthenticated: true,
        isLoading: false,
        can: (chave: string) => !negadas.includes(chave),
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

function osCompleta(selo: SeloDeNivel | null): OsCompleta {
    return {
        id: OS_ID,
        numero: 1234,
        status: "InProgress",
        statusRotulo: "Em execução",
        origem: "WalkIn",
        cliente: cliente(selo),
        veiculo: VEICULO,
        mecanico: null,
        prazo: "2026-12-10T18:00:00Z",
        atrasada: false,
        clienteAguardando: false,
        total: 1289.9,
        temOrcamentoPendente: false,
        atualizadoEm: "2026-12-06T14:03:00Z",
        prioridade: "Normal",
        queixa: "Barulho na frente ao passar em lombada",
        diagnostico: null,
        dtc: null,
        notasInternas: null,
        kmEntrada: 146900,
        kmSaida: null,
        combustivelEntrada: 4,
        itensDeixados: null,
        checkInIncompleto: false,
        baiaId: null,
        baiaNome: null,
        agendamentoId: null,
        radarSugestaoId: null,
        filaPapel: null,
        responsavel: null,
        garantiaDeOsId: null,
        garantiaDeOsNumero: null,
        recebidaEm: "2026-12-05T13:00:00Z",
        prontaEm: null,
        entregueEm: null,
        canceladaEm: null,
        motivoCancelamento: null,
        clienteRespondeuEm: null,
        totalMaoDeObra: 400,
        totalPecas: 889.9,
        totalTaxas: 0,
        totalTerceiros: 0,
        totalDesconto: 0,
        totalPago: 0,
        statusPagamento: "Pending",
        termoEntrega: null,
        fiscal: null,
        criadaEm: "2026-12-05T12:00:00Z",
        rowVersion: 7,
    };
}

function detalhe(selo: SeloDeNivel | null): OsDetalhe {
    return {
        os: osCompleta(selo),
        checkin: null,
        orcamento: null,
        versoesOrcamento: [],
        itens: [],
        workLogsAbertos: [],
        pedidosDePeca: [],
        anexos: [],
        aceites: [],
        contatos: [],
        notas: [],
        garantias: [],
        pagamentos: null,
        acoesPermitidas: [],
        transicoesPermitidas: ["Ready"],
        linkPublico: "https://app.local/p/os/abc",
    };
}

async function renderizar(selo: SeloDeNivel | null, semPermissoes: string[] = []) {
    negadas = semPermissoes;
    const { default: OsDetalhePage } = await import("@/pages/os/detalhe");
    const qc = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity } } });
    qc.setQueryData(osKeys.detalhe(TENANT_ID, OS_ID), detalhe(selo));

    return renderToStaticMarkup(
        <QueryClientProvider client={qc}>
            <MemoryRouter initialEntries={[`/os/${OS_ID}`]}>
                <Routes>
                    <Route path="/os/:id" element={<OsDetalhePage />} />
                </Routes>
            </MemoryRouter>
        </QueryClientProvider>,
    );
}

describe("/os/:id · selo de nível no cabeçalho", () => {
    it("mostra degrau e marca ao lado do cliente", async () => {
        const html = await renderizar(OURO_E_PARCEIRO);

        expect(html).toContain("OS #1234");
        expect(html).toContain("Sidney Mota");
        expect(html).toContain("Cliente Ouro");
        expect(html).toContain("Parceiro");
        // Página em branco é o sintoma que este teste existe para pegar.
        expect(html.length).toBeGreaterThan(2000);
    });

    it("o selo vem depois do cliente e ainda dentro do cabeçalho", async () => {
        const html = await renderizar(OURO_E_PARCEIRO);

        // Ordem: placa → cliente → selo → ações do cabeçalho (Ligar/WhatsApp/Manuais/Imprimir).
        expect(html.indexOf("ABC-1D23")).toBeLessThan(html.indexOf("Sidney Mota"));
        expect(html.indexOf("Sidney Mota")).toBeLessThan(html.indexOf("Cliente Ouro"));
        expect(html.indexOf("Cliente Ouro")).toBeLessThan(html.indexOf("Imprimir"));
    });

    it("sem selo o cabeçalho fica igual, sem buraco", async () => {
        const html = await renderizar(null);

        expect(html).toContain("OS #1234");
        expect(html).toContain("Sidney Mota");
        expect(html).toContain("ABC-1D23");
        expect(html).not.toContain("Cliente Ouro");
        expect(html).not.toContain("Parceiro");
        expect(html).not.toContain("Nível");
    });

    it("em 390 px o nome do cliente encurta e a placa fica inteira", async () => {
        const html = await renderizar(OURO_E_PARCEIRO);

        expect(html).toContain("ABC-1D23");
        expect(html).toMatch(/flex min-w-0 flex-wrap/);
    });
});

describe("/os/:id · porta de entrada da biblioteca técnica", () => {
    it("oferece 'Manuais e diagramas' nas ações do cabeçalho", async () => {
        const html = await renderizar(OURO_E_PARCEIRO);

        expect(html).toContain("Manuais e diagramas");
        // Ao lado das outras ações do cliente/OS, não escondido num menu.
        expect(html.indexOf("Manuais e diagramas")).toBeLessThan(html.indexOf("Imprimir"));
    });

    it("sem `tecnico.ver` o botão não aparece (e a tela continua inteira)", async () => {
        const html = await renderizar(OURO_E_PARCEIRO, ["tecnico.ver"]);

        expect(html).not.toContain("Manuais e diagramas");
        expect(html).toContain("Imprimir");
        expect(html).toContain("OS #1234");
    });
});
