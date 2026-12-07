// Teste de RENDER da tela de Relatórios, pelo mesmo motivo do Início: um componente que lança no
// render passa por qualquer teste de unidade e derruba a página inteira. Esta tela carrega recharts
// e nove cartões, cada um com o seu `useQuery` — é onde um gráfico com `data` nulo apareceria.
//
// O que se prova aqui:
//   · a tela monta para Dono (nove cartões), Comercial (só o Radar) e Financeiro (só dinheiro) —
//     e a lista vem do servidor, não de um `if` por papel escondido na tela;
//   · um cartão que FALHOU mostra o erro dentro da própria moldura e os outros continuam de pé;
//   · o Radar indisponível aparece como convite, nunca como funil zerado.
import { renderToStaticMarkup } from "react-dom/server";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { MemoryRouter } from "react-router";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { CartaoDeRelatorio } from "@/components/features/relatorios/cartao-de-relatorio";
import type {
    RelatorioDeFaturamento,
    RelatorioDeOs,
    RelatorioDoRadar,
    RelatoriosDisponiveis,
} from "@/lib/api/relatorios";
import { relatoriosKeys } from "@/lib/api/relatorios";
import type { UserRole } from "@/lib/api/types";
import { PERIODO_PADRAO, agrupamentoSugerido, periodoDeRelatorioParaDatas } from "@/lib/labels/relatorios";

const sessao = vi.hoisted(() => ({ papel: "Owner" as UserRole, tenantId: "tenant-1" }));

vi.mock("@/lib/auth", async () => {
    const { can, canAny } = await import("@/lib/permissions");
    return {
        useAuth: () => ({
            user: { id: "u-1", nome: "Sidney Mota", papel: sessao.papel, avatarUrl: null, cor: null },
            tenant: { id: sessao.tenantId, nome: "Maré Auto", timezone: "America/Sao_Paulo", logoUrl: null, telefone: null },
            settings: { modulos: { estoque: true, financeiro: true, comissao: false, pesquisa: true, radar: true, filiais: false } },
            permissoes: [],
            role: sessao.papel,
            isAuthenticated: true,
            isLoading: false,
            login: vi.fn(),
            loginWithTokens: vi.fn(),
            logout: vi.fn(),
            refreshMe: vi.fn(),
            hasRole: (...p: UserRole[]) => p.includes(sessao.papel),
            can: (chave: string) => can(sessao.papel, chave),
            canAny: (chaves: string[]) => canAny(sessao.papel, chaves),
            permissionFlags: { MechanicSeesCustomerPhone: true, MechanicCanDeliver: false, MechanicCanSendQuote: true },
            setPermissionFlags: vi.fn(),
        }),
    };
});

import RelatoriosPage from "./index";

// O filtro sai da MESMA função que a página usa, e não de datas fixas: data fixa faria o teste
// passar hoje e falhar amanhã, que é pior que não ter teste.
const FILTRO = { ...periodoDeRelatorioParaDatas(PERIODO_PADRAO), agrupar: agrupamentoSugerido(PERIODO_PADRAO) };

function disponiveis(chaves: string[]): RelatoriosDisponiveis {
    return {
        relatorios: chaves.map((c) => ({ chave: c, nome: c })),
        modulos: { financeiro: true, estoque: true, radar: true, pesquisa: true },
    };
}

const faturamento: RelatorioDeFaturamento = {
    periodo: "08/11/2026 a 07/12/2026",
    baldes: [
        { chave: "2026-12-06", rotulo: "06/12", maoDeObra: 600, pecas: 300, terceiros: 0, taxas: 20, descontos: 0, total: 920, osEntregues: 2 },
        { chave: "2026-12-07", rotulo: "07/12", maoDeObra: 0, pecas: 0, terceiros: 0, taxas: 0, descontos: 0, total: 0, osEntregues: 0 },
    ],
    totais: { chave: "total", rotulo: "Total", maoDeObra: 600, pecas: 300, terceiros: 0, taxas: 20, descontos: 50, total: 920, osEntregues: 2 },
    ticketMedio: 460,
};

const os: RelatorioDeOs = {
    periodo: "08/11/2026 a 07/12/2026",
    porStatus: [
        { status: "InProgress", rotulo: "Em execução", quantidade: 3 },
        { status: "Delivered", rotulo: "Entregue", quantidade: 8 },
    ],
    porOrigem: [
        { origem: "WalkIn", rotulo: "Balcão", quantidade: 7 },
        { origem: "Radar", rotulo: "Radar", quantidade: 4 },
    ],
    criadas: 11,
    entregues: 8,
    canceladas: 1,
    tempoPorEtapa: [
        { status: "Diagnosing", rotulo: "Em diagnóstico", horasMedias: 3.5, amostras: 8 },
        { status: "QuoteSent", rotulo: "Orçamento enviado", horasMedias: 11.2, amostras: 8 },
    ],
    horasDePortaAPorta: 26.4,
    aprovacao: {
        enviados: 9,
        aprovados: 5,
        parcialmenteAprovados: 1,
        recusados: 2,
        expirados: 1,
        taxaPorOrcamento: 66.7,
        itensEnviados: 24,
        itensAprovados: 15,
        itensRecusados: 7,
        taxaPorItem: 62.5,
    },
};

const radar: RelatorioDoRadar = {
    periodo: "08/11/2026 a 07/12/2026",
    funil: {
        disponivel: true,
        geradas: 40,
        exibidas: 31,
        matches: 12,
        respondidas: 7,
        agendadas: 4,
        entregues: 3,
        receita: 3200,
        taxaDeMatch: 30,
        taxaDeConversao: 25,
        etapas: [
            { chave: "geradas", rotulo: "Geradas", quantidade: 40 },
            { chave: "matches", rotulo: "Match", quantidade: 12 },
            { chave: "entregues", rotulo: "Entregues", quantidade: 3 },
        ],
        porUsuario: [{ usuarioId: "u-9", nome: "Carla Comercial", matches: 12, entregues: 3, receita: 3200 }],
    },
};

interface Semente {
    chaves: string[];
    /** Dados por cartão; ausente = o cartão fica "carregando". */
    dados?: Record<string, unknown>;
}

function renderizar(papel: UserRole, semente: Semente) {
    sessao.papel = papel;

    const queryClient = new QueryClient({
        defaultOptions: { queries: { retry: false, staleTime: Infinity, gcTime: Infinity } },
    });
    queryClient.setQueryData(relatoriosKeys.disponiveis(sessao.tenantId), disponiveis(semente.chaves));

    for (const [chave, dado] of Object.entries(semente.dados ?? {})) {
        const key = chave === "resumos" ? relatoriosKeys.resumos(sessao.tenantId) : relatoriosKeys.cartao(sessao.tenantId, chave, FILTRO);
        queryClient.setQueryData(key, dado);
    }

    return renderToStaticMarkup(
        <QueryClientProvider client={queryClient}>
            <MemoryRouter initialEntries={["/relatorios"]}>
                <RelatoriosPage />
            </MemoryRouter>
        </QueryClientProvider>,
    );
}

beforeEach(() => {
    sessao.papel = "Owner";
});

describe("Relatórios · render", () => {
    it("Dono recebe os nove cartões e a tela monta com gráfico e tabela", () => {
        const html = renderizar("Owner", {
            chaves: ["faturamento", "os", "mecanicos", "clientes", "catalogo", "radar", "financeiro", "estoque", "resumos"],
            dados: { faturamento, os, radar },
        });

        expect(html).toContain("Relatórios");
        expect(html).toContain("Faturamento");
        expect(html).toContain("Ordens de serviço");
        expect(html).toContain("Produtividade");
        expect(html).toContain("Funil do Radar");
        // Indicadores e tabelas renderizados de verdade.
        expect(html).toContain("Ticket médio");
        expect(html).toContain("Tempo médio por etapa");
        expect(html).toContain("Balcão");
        // Seletor de período com a classe que impõe 44 px a todo controle (CONTEXTO §5.4).
        expect(html).toContain("linha-de-filtros");
    });

    it("Comercial recebe só o cartão do Radar (o recorte é do servidor)", () => {
        const html = renderizar("Sales", { chaves: ["radar"], dados: { radar } });

        expect(html).toContain("Funil do Radar");
        expect(html).not.toContain("Produtividade");
        expect(html).not.toContain("Abaixo do mínimo");
    });

    it("Financeiro recebe dinheiro e faturamento, e nada de equipe", () => {
        const html = renderizar("Finance", { chaves: ["faturamento", "financeiro"], dados: { faturamento } });

        expect(html).toContain("Faturamento");
        expect(html).toContain("Financeiro");
        expect(html).not.toContain("Produtividade");
    });

    it("cartão sem dado não impede o cartão vizinho de renderizar inteiro", () => {
        // Só `os` tem dado no cache; `faturamento` fica carregando. O importante é que o vizinho
        // aparece COMPLETO — um cartão pendente ou quebrado não pode levar os outros com ele.
        const html = renderizar("Owner", { chaves: ["faturamento", "os"], dados: { os } });

        expect(html).toContain("Ordens de serviço");
        expect(html).toContain("Tempo médio por etapa");
        expect(html).toContain("26,4 h");
        expect(html).toContain("Carregando");
    });

    it("a moldura do cartão mostra o erro DENTRO dela, com 'Tentar de novo'", () => {
        // Estado de erro testado no componente, e não pelo cache: `renderToStaticMarkup` não roda
        // efeitos, então nenhuma consulta chega a falhar de verdade num render de servidor.
        const html = renderToStaticMarkup(
            <MemoryRouter>
                <CartaoDeRelatorio
                    titulo="Faturamento"
                    descricao="Mão de obra, peças, terceiros e descontos"
                    error={new Error("falhou")}
                    onRetry={() => {}}
                    onExportar={() => {}}
                >
                    <p>conteúdo que não deve aparecer</p>
                </CartaoDeRelatorio>
            </MemoryRouter>,
        );

        expect(html).toContain("Faturamento");
        expect(html).toContain("Não deu para carregar");
        expect(html).toContain("Tentar de novo");
        expect(html).not.toContain("conteúdo que não deve aparecer");
        // Erro não oferece exportar CSV de nada.
        expect(html).not.toContain("Exportar CSV");
    });

    it("Radar indisponível aparece como convite, nunca como funil zerado", () => {
        const html = renderizar("Owner", {
            chaves: ["radar"],
            dados: {
                radar: {
                    periodo: "08/11/2026 a 07/12/2026",
                    funil: { ...radar.funil, disponivel: false, geradas: 0, matches: 0, entregues: 0, receita: 0, etapas: [], porUsuario: [] },
                },
            },
        });

        expect(html).toContain("Radar sem dados");
        expect(html).toContain("Ligue o Radar");
        expect(html).not.toContain("Taxa de match");
    });

    it("sem nenhum relatório no acesso, a tela explica em vez de ficar vazia", () => {
        const html = renderizar("Owner", { chaves: [] });

        expect(html).toContain("Nenhum relatório no seu acesso");
    });

    it("cartão sem dado no cache mostra o esqueleto no formato de gráfico", () => {
        const html = renderizar("Owner", { chaves: ["faturamento"] });

        expect(html).toContain("Carregando");
        expect(html).toContain("aria-busy");
    });
});
