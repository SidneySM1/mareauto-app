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
    fotoUrl: null,
    fotos: [],
};

async function renderizar(semPermissoes: string[] = [], ficha: VeiculoFicha = FICHA) {
    negadas = semPermissoes;
    const { default: VeiculoFichaPage } = await import("@/pages/veiculos/ficha");
    const qc = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity } } });
    qc.setQueryData(veiculosKeys.ficha(TENANT_ID, VEICULO_ID), ficha);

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

// VEI-09: a foto do CARRO, e a legenda que diz de onde ela veio. Sem a legenda, ver um carro de
// outra cor e não saber se é o carro do cliente ou o catálogo é exatamente a confusão que esta
// coluna existe para não ter.
/** A legenda embaixo do retrato (o `figcaption` do `VehiclePreview`). */
const legendaDe = (html: string) => /<figcaption[^>]*>([^<]*)</.exec(html)?.[1] ?? "";

describe("/veiculos/:id · retrato do carro", () => {
    const foto = {
        id: "f-1",
        url: "/api/arquivos/tenants/x/os/frente.jpg",
        angulo: "FrontLeft",
        anguloRotulo: "Dianteira esquerda",
        osNumero: 1180,
        tiradaEm: "2026-11-12T13:00:00Z",
    };

    it("sem foto de entrada, a legenda continua creditando a prévia do modelo", async () => {
        const html = await renderizar([], {
            ...FICHA,
            previa: { imagemUrl: "/api/vehicles/preview/imagem", source: "wikipedia", title: "Honda Civic" },
        });

        expect(html).toContain("Wikipedia");
    });

    it("com foto de entrada, mostra a foto e diz de qual entrada ela veio", async () => {
        const html = await renderizar([], { ...FICHA, fotoUrl: foto.url, fotos: [foto] });

        expect(html).toContain(foto.url);
        expect(legendaDe(html)).toContain("Entrada #1180");
        expect(legendaDe(html)).toContain("dianteira esquerda");
        // E a prévia do modelo não aparece mais como fonte.
        expect(html).not.toContain("Wikipedia");
    });

    it("imagem trocada à mão ganha da foto de entrada na legenda", async () => {
        // VEI-08: quem subiu uma foto decidiu. A ficha tem de DIZER que foi decisão de gente.
        const html = await renderizar([], { ...FICHA, imagemPropria: true, fotoUrl: foto.url, fotos: [foto] });

        // A LEGENDA é o que se mede: "Entrada #1180" continua no `title` de cada miniatura da
        // faixa, e tem de continuar — a faixa não some porque alguém trocou a imagem.
        expect(legendaDe(html)).toBe("Imagem enviada pela oficina");
        expect(html).toContain(foto.url);
    });
});
