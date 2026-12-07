// TESTE DE RENDER da ficha do veículo (TELAS §3.17) na costura que esta onda entregou: a porta de
// entrada da BIBLIOTECA TÉCNICA (API §26).
//
// A gaveta de manuais foi entregue pronta e sem nenhum botão que a abrisse. Este arquivo garante os
// dois lugares em que ela precisa abrir pela ficha: o botão existe, está sob `tecnico.ver` (que é de
// toda a oficina, inclusive do auxiliar) e a tela monta com a gaveta na árvore sem lançar.
//
// O CONTEÚDO da gaveta não sai aqui: o `Drawer` usa `ModalOverlay` do react-aria, que renderiza por
// portal e devolve `null` sem DOM. Ele tem o teste dele em
// `components/features/tecnico/manuais-sheet.test.tsx`; o que faltava era justamente o caminho até
// lá, que é o que este arquivo cobre.
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { renderToStaticMarkup } from "react-dom/server";
import { MemoryRouter, Route, Routes } from "react-router";
import { describe, expect, it, vi } from "vitest";
import type { VeiculoFicha } from "@/lib/api/veiculos";
import { veiculosKeys } from "@/lib/api/veiculos";

vi.setConfig({ testTimeout: 20_000 });

const TENANT_ID = "11111111-1111-1111-1111-111111111111";
const VEICULO_ID = "v-1";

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

const FICHA: VeiculoFicha = {
    veiculo: {
        id: VEICULO_ID,
        placa: "ABC1D23",
        placaFormatada: "ABC-1D23",
        formatoPlaca: "Mercosul",
        marca: "Volkswagen",
        modelo: "GOL 1.6 MI TOTAL FLEX 8V 4P",
        familia: "Gol",
        anoModelo: 2012,
        cor: "Branco",
        kmAtual: 146900,
        imagemUrl: null,
        logoUrl: null,
        categoria: "Car",
    },
    cliente: { id: "c-1", nome: "Sidney Mota", telefone: "5585999990000", telefoneMascarado: "(85) 9****-0000", temWhatsApp: true, tipo: "Individual" },
    tecnicos: {
        chassi: null,
        renavam: null,
        categoria: "Car",
        versao: null,
        anoModelo: 2012,
        anoFabricacao: 2011,
        combustivel: "Flex",
        cambio: "Manual",
        motor: "1.6",
        temCorreiaDentada: true,
        kmAtual: 146900,
    },
    fipe: null,
    km: [],
    mediaDiariaKm: null,
    osAberta: null,
    ultimaVisita: "2026-06-01T12:00:00Z",
    observacoes: null,
    radarExcluido: false,
    radarExcluidoMotivo: null,
    status: "Active",
    imagemPropria: false,
    logoUrl: "/api/vehicles/brands/Volkswagen/logo",
    previa: null,
};

async function renderizar(semPermissoes: string[] = []) {
    negadas = semPermissoes;
    const { default: VeiculoFichaPage } = await import("@/pages/veiculos/ficha");
    const qc = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity } } });
    qc.setQueryData(veiculosKeys.ficha(TENANT_ID, VEICULO_ID), FICHA);

    return renderToStaticMarkup(
        <QueryClientProvider client={qc}>
            <MemoryRouter initialEntries={[`/veiculos/${VEICULO_ID}`]}>
                <Routes>
                    <Route path="/veiculos/:id" element={<VeiculoFichaPage />} />
                </Routes>
            </MemoryRouter>
        </QueryClientProvider>,
    );
}

describe("/veiculos/:id · porta de entrada da biblioteca técnica", () => {
    it("renderiza a ficha e oferece 'Manuais e diagramas'", async () => {
        const html = await renderizar();

        expect(html).toContain("ABC-1D23");
        expect(html).toContain("Volkswagen Gol 2012");
        expect(html).toContain("Manuais e diagramas");
        // Página em branco é o sintoma que este teste existe para pegar.
        expect(html.length).toBeGreaterThan(2000);
    });

    it("o botão fica junto das outras ações do veículo", async () => {
        const html = await renderizar();

        expect(html.indexOf("Nova entrada")).toBeLessThan(html.indexOf("Manuais e diagramas"));
    });

    it("sem `tecnico.ver` o botão não aparece (e a ficha continua inteira)", async () => {
        const html = await renderizar(["tecnico.ver"]);

        expect(html).not.toContain("Manuais e diagramas");
        expect(html).toContain("ABC-1D23");
        expect(html).toContain("Registrar km");
    });
});
