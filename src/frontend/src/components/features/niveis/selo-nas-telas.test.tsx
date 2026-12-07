// O SELO DE NÍVEL NAS TELAS DOS OUTROS MÓDULOS (NIVEIS §1.5 e §2.5; API §25).
//
// POR QUE ESTE ARQUIVO EXISTE: `selo-de-nivel.test.tsx` prova que os componentes do selo funcionam.
// Isso não prova NADA sobre o produto — o selo foi entregue invisível, sem nenhuma tela montando-o.
// Aqui o que está sob teste é o COSTURADO: o card do cliente, o card/linha da OS, o cartão do Radar
// e o resultado da busca global renderizam o selo quando o DTO traz, e NÃO renderizam nada quando
// não traz (módulo desligado, cliente sem degrau e sem marca).
//
// Renderizador: `renderToStaticMarkup` de `react-dom/server`. Não há jsdom nem @testing-library
// neste projeto, e os efeitos não rodam — o que se garante é que a árvore MONTA e que o conteúdo
// que importa sai no HTML. Qualquer `throw` em tempo de render vira teste vermelho, que é
// exatamente o defeito "a tela subiu em branco" que passou por esta base antes.
import { renderToStaticMarkup } from "react-dom/server";
import { MemoryRouter } from "react-router";
import { describe, expect, it, vi } from "vitest";
import { CommandPaletteResults } from "@/components/features/busca/command-palette-results";
import { CustomerCard } from "@/components/features/clientes/customer-card";
import { OsCard } from "@/components/features/os/os-card";
import { RadarCard } from "@/components/features/radar/radar-card";
import type { BuscaResultado } from "@/lib/api/busca";
import type { ClienteLista } from "@/lib/api/clientes";
import type { CartaoDoRadar } from "@/lib/api/radar";
import type { ClienteResumo, OsResumo, SeloDeNivel, VeiculoResumo } from "@/lib/api/types";

vi.mock("@/lib/notify", () => ({
    notify: { success: () => {}, warning: () => {}, error: () => {} },
}));

const html = (node: React.ReactNode) => renderToStaticMarkup(<MemoryRouter>{node}</MemoryRouter>);

/** Degrau + marca, como o backend entrega embutido: `{degrau:{nome,cor,ordem}, vip:bool}`. */
const OURO_E_PARCEIRO: SeloDeNivel = {
    degrau: { nome: "Cliente Ouro", cor: "amber", ordem: 3 },
    vip: true,
    vipNome: "Parceiro",
    vipCor: "purple",
};

/** Só o degrau — o caso mais comum: a escada calculada, sem marca. */
const SO_OURO: SeloDeNivel = { degrau: { nome: "Cliente Ouro", cor: "amber", ordem: 3 }, vip: false, vipNome: null, vipCor: null };

/** Só a marca: NIVEIS §2.5 — dá para ser Cliente+ sem degrau. VIP não é "um degrau acima". */
const SO_MARCA: SeloDeNivel = { degrau: null, vip: true, vipNome: "Cliente+", vipCor: "brand" };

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

function clienteResumo(selo?: SeloDeNivel | null): ClienteResumo {
    return {
        id: "c-1",
        nome: "Sidney Mota",
        telefone: "5585999990000",
        telefoneMascarado: "(85) 9****-0000",
        temWhatsApp: true,
        tipo: "Individual",
        selo: selo ?? null,
    };
}

function clienteDaLista(selo?: SeloDeNivel | null): ClienteLista {
    return {
        id: "c-1",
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
        selo: selo ?? null,
    };
}

function osResumo(selo?: SeloDeNivel | null): OsResumo {
    return {
        id: "o-1",
        numero: 1234,
        status: "InProgress",
        statusRotulo: "Em execução",
        origem: "WalkIn",
        cliente: clienteResumo(selo),
        veiculo: VEICULO,
        mecanico: null,
        prazo: null,
        atrasada: false,
        clienteAguardando: false,
        total: 1289.9,
        temOrcamentoPendente: false,
        atualizadoEm: "2026-12-06T14:03:00Z",
    };
}

function cartaoDoRadar(selo?: SeloDeNivel | null): CartaoDoRadar {
    return {
        id: "s-1",
        prioridade: "Critical",
        prioridadeRotulo: "Crítica",
        score: 436,
        veiculo: { ...VEICULO, kmAtual: 146900 },
        cliente: {
            id: "c-1",
            primeiroNome: "Sidney",
            nome: "Sidney Mota",
            temWhatsApp: true,
            consentimentoMarketing: true,
            ultimaVisitaEm: "2026-03-14",
            totalOs: 4,
            selo: selo ?? null,
        },
        headline: "Civic 2008 de Sidney: pastilhas vencidas",
        body: "Pastilhas de freio vencidas pelo plano preventivo.",
        messagePreview: "Oi Sidney, aqui é da Maré Auto.",
        sinais: [],
        servicosSugeridos: [],
        kmEstimado: 148000,
        kmEhEstimado: true,
        enviavel: true,
        motivoNaoEnviavel: null,
        iaFallback: false,
        expiraEm: "2026-12-20T12:00:00Z",
        puladaPorMim: false,
        exibicoes: 0,
    } as CartaoDoRadar;
}

function resultadoDeBusca(selo?: SeloDeNivel | null): BuscaResultado {
    const cliente = clienteResumo(selo);
    return {
        q: "Sidney",
        tipoDetectado: "texto",
        acoes: [],
        os: [osResumo(selo)],
        veiculos: [{ veiculo: VEICULO, cliente, ultimaVisita: "2026-06-01T12:00:00Z" }],
        clientes: [{ cliente, veiculos: 2 }],
    };
}

/** Os quatro lugares de API §25, cada um com a função que monta o pedaço de tela. */
const TELAS: { nome: string; render: (selo?: SeloDeNivel | null) => string }[] = [
    { nome: "card do cliente", render: (selo) => html(<CustomerCard cliente={clienteDaLista(selo)} />) },
    { nome: "card da OS", render: (selo) => html(<OsCard os={osResumo(selo)} showTotal />) },
    { nome: "cartão do Radar", render: (selo) => html(<RadarCard cartao={cartaoDoRadar(selo)} variante="lista" />) },
    { nome: "busca global", render: (selo) => html(<CommandPaletteResults resultado={resultadoDeBusca(selo)} />) },
];

describe("selo de nível nas telas dos outros módulos", () => {
    it.each(TELAS)("$nome mostra o degrau e a marca quando o DTO traz", ({ render }) => {
        const markup = render(OURO_E_PARCEIRO);

        expect(markup).toContain("Cliente Ouro");
        // O nome da marca é o que a OFICINA escolheu. Fixar "Cliente+" no código seria mentir para
        // quem renomeou a marca para "Parceiro" (NIVEIS §2.2).
        expect(markup).toContain("Parceiro");
        // Degrau e marca são dois selos lado a lado, não um só (NIVEIS §2.5).
        expect(markup.indexOf("Cliente Ouro")).toBeLessThan(markup.indexOf("Parceiro"));
    });

    it.each(TELAS)("$nome mostra o nível com o tooltip da ordem", ({ render }) => {
        expect(render(SO_OURO)).toContain("Nível 3: Cliente Ouro");
    });

    it.each(TELAS)("$nome aceita só a marca, sem degrau", ({ render }) => {
        const markup = render(SO_MARCA);

        expect(markup).toContain("Cliente+");
        expect(markup).not.toContain("Cliente Ouro");
    });

    it.each(TELAS)("$nome NÃO mostra selo nenhum com o módulo desligado", ({ render }) => {
        // `selo: null` é exatamente o que o backend manda com `TiersEnabled=false`.
        const markup = render(null);

        expect(markup).not.toContain("Cliente Ouro");
        expect(markup).not.toContain("Cliente+");
        expect(markup).not.toContain("Parceiro");
        expect(markup).not.toContain("Nível");
        // E a tela continua inteira: o resto do conteúdo não depende do selo.
        expect(markup).toContain("Sidney Mota");
    });

    it.each(TELAS)("$nome não quebra quando o campo `selo` nem existe no DTO", ({ render }) => {
        // Front novo contra backend antigo (ou DTO de outro módulo que ainda não embutiu o selo).
        expect(() => render(undefined)).not.toThrow();
        expect(render(undefined)).toContain("Sidney Mota");
    });
});

describe("selo em 390 px", () => {
    // A regra: em linha de lista o selo NÃO empurra nome e placa para fora. Quem encurta é o nome
    // (`truncate` com `min-w-0`); o selo é `shrink-0` e a linha é `flex-wrap`, então ele desce em
    // vez de espremer a placa. Sem o `min-w-0` no irmão, o `truncate` não tem efeito nenhum dentro
    // de um flex — é a armadilha clássica, e é por isso que o teste olha as duas classes juntas.
    it("a linha do cliente no card da OS encurta o NOME, não a placa", () => {
        const markup = html(<OsCard os={osResumo(OURO_E_PARCEIRO)} showTotal />);

        expect(markup).toContain("ABC-1D23");
        expect(markup).toMatch(/flex min-w-0 flex-wrap[^"]*"/);
        expect(markup).toMatch(/min-w-0 truncate[^"]*">Sidney Mota/);
    });

    it("o selo nunca encolhe nem quebra o nome do degrau no meio", () => {
        const markup = html(<OsCard os={osResumo(OURO_E_PARCEIRO)} />);

        // `shrink-0` vem do próprio `SeloDeNivel`/`SeloVip`: o selo é a informação inteira ou nada.
        expect(markup).toContain("shrink-0");
        expect(markup).toContain("Cliente Ouro");
    });
});

describe("selo na busca global", () => {
    it("vai no `trailing` da linha, sem disputar com o nome do cliente", () => {
        const markup = html(<CommandPaletteResults resultado={resultadoDeBusca(OURO_E_PARCEIRO)} />);

        // O nome é o que a pessoa está lendo; o selo vem depois dele no HTML.
        expect(markup.indexOf("Sidney Mota")).toBeLessThan(markup.indexOf("Cliente Ouro"));
        // A paleta continua com os três grupos de API §22.
        expect(markup).toContain("Clientes");
        expect(markup).toContain("Veículos");
        expect(markup).toContain("Ordens de serviço");
    });
});
