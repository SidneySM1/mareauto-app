// TESTE DE RENDER DO INÍCIO, UM POR PAPEL.
//
// POR QUE ESTE ARQUIVO EXISTE, e por que ele renderiza de verdade em vez de só conferir rótulo:
// na onda passada a tela de Lembretes subiu EM BRANCO e nenhum teste pegou, porque os testes
// cobriam só os rótulos e o cliente de API. Um componente que lança no render (um `Checkbox` do
// react-aria sem `slot` dentro de `Table`, um `.map` em campo nulo) passa por qualquer teste de
// unidade e derruba a página.
//
// O Início é a PRIMEIRA tela do sistema: se ela cair, o sistema parece morto. Então aqui a página
// inteira é renderizada, com os cinco componentes de `features/inicio`, uma vez para cada papel —
// e com os campos nulos que cada papel realmente recebe do servidor (o mecânico não recebe
// `firstRun` nem `integracoesComErro`; o Financeiro não recebe `agendaHoje`).
//
// COMO, SEM JSDOM: `renderToStaticMarkup` do react-dom/server executa todo o corpo dos componentes
// e lança no mesmo lugar que o navegador lançaria. Não roda `useEffect` nem eventos — por isso o
// cache do TanStack Query é PRÉ-CARREGADO, para `useQuery` devolver dado em vez de "carregando" e
// os componentes de conteúdo serem de fato exercitados. O repositório não tem jsdom nem
// @testing-library, e `package.json` não é deste módulo.
import { renderToStaticMarkup } from "react-dom/server";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { MemoryRouter } from "react-router";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { Inicio } from "@/lib/api/relatorios";
import { relatoriosKeys } from "@/lib/api/relatorios";
import type { UserRole } from "@/lib/api/types";
import { can as canByMatrix } from "@/lib/permissions";

// Sessão falsa: o `AuthProvider` real leria localStorage e chamaria o /me num efeito que o
// renderToStaticMarkup não executa, e a tela sairia sempre sem usuário. Aqui o papel é escolhido
// pelo teste e o `can` é a MATRIZ DE VERDADE (`permissions.ts`), não um dublê que sempre diz sim.
const sessao = vi.hoisted(() => ({ papel: "Owner" as UserRole, tenantId: "tenant-1", usuarioId: "u-1" }));

vi.mock("@/lib/auth", async () => {
    const { can, canAny } = await import("@/lib/permissions");
    return {
        useAuth: () => ({
            user: { id: sessao.usuarioId, nome: "Sidney Mota", papel: sessao.papel, avatarUrl: null, cor: null },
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
            hasRole: (...papeis: UserRole[]) => papeis.includes(sessao.papel),
            can: (chave: string) => can(sessao.papel, chave),
            canAny: (chaves: string[]) => canAny(sessao.papel, chaves),
            permissionFlags: { MechanicSeesCustomerPhone: true, MechanicCanDeliver: false, MechanicCanSendQuote: true },
            setPermissionFlags: vi.fn(),
        }),
    };
});

import InicioPage from "./index";

/** Resposta de `GET /api/inicio` para um papel, com os blocos que ESSE papel recebe. */
function respostaDoInicio(papel: UserRole, sobrepor: Partial<Inicio> = {}): Inicio {
    const soAsProprias = papel === "Mechanic" || papel === "MechanicAssistant";
    const veDinheiro = canByMatrix(papel, "financeiro.ver");
    const veAgenda = canByMatrix(papel, "agenda.ver");
    const veRadar = canByMatrix(papel, "radar.ver");
    const veConfig = canByMatrix(papel, "configuracoes.editar");

    return {
        papel,
        papelRotulo: papel,
        saudacao: "Bom dia",
        hoje: "2026-12-07",
        kpis: {
            escopo: soAsProprias ? "proprio" : "oficina",
            patioPorStatus: [
                { status: "InProgress", rotulo: "Em execução", quantidade: 3 },
                { status: "Ready", rotulo: "Pronto", quantidade: 2 },
            ],
            noPatio: 5,
            aguardandoCliente: 1,
            prontos: 2,
            atrasadas: 1,
            aguardandoPecas: 1,
            faturamentoDia: veDinheiro ? 1289.9 : null,
            aReceber: veDinheiro ? 430 : null,
        },
        atencao: soAsProprias
            ? [{ tipo: "overdue", tipoRotulo: "Prazo vencido", rotulo: "1 OS com prazo vencido", quantidade: 1, link: "/os?prazo=vencidas", severidade: "Critical", severidadeRotulo: "Crítico" }]
            : [
                  { tipo: "overdue", tipoRotulo: "Prazo vencido", rotulo: "1 OS com prazo vencido", quantidade: 1, link: "/os?prazo=vencidas", severidade: "Critical", severidadeRotulo: "Crítico" },
                  { tipo: "messages_failed", tipoRotulo: "Mensagem não enviada", rotulo: "2 mensagens não enviadas", quantidade: 2, link: "/mensagens?aba=fila&status=Failed", severidade: "Critical", severidadeRotulo: "Crítico" },
                  { tipo: "quotes_waiting", tipoRotulo: "Orçamento sem resposta", rotulo: "3 orçamentos sem resposta há mais de 24 h", quantidade: 3, link: "/os?status=QuoteSent", severidade: "Warning", severidadeRotulo: "Atenção" },
                  { tipo: "ready_not_collected", tipoRotulo: "Pronto e não retirado", rotulo: "1 carro pronto e não retirado", quantidade: 1, link: "/os?status=Ready", severidade: "Warning", severidadeRotulo: "Atenção" },
                  { tipo: "stale_os", tipoRotulo: "OS sem movimento", rotulo: "2 OS sem movimento há mais de 48 h", quantidade: 2, link: "/os?filtro=paradas", severidade: "Warning", severidadeRotulo: "Atenção" },
                  { tipo: "low_scores", tipoRotulo: "Avaliação baixa sem retorno", rotulo: "1 avaliação baixa sem retorno", quantidade: 1, link: "/pesquisas?filtro=retorno", severidade: "Critical", severidadeRotulo: "Crítico" },
              ],
        agendaHoje: veAgenda
            ? [
                  { id: "ag-1", hora: "08:00", cliente: "Sidney Mota", veiculo: "Civic 2008", placa: "ABC1D23", motivo: "Revisão de 150 mil", status: "Confirmed", statusRotulo: "Confirmado", osId: null },
                  { id: "ag-2", hora: "09:30", cliente: "Ana Lima", veiculo: "Onix 2019", placa: null, motivo: "Troca de óleo", status: "Scheduled", statusRotulo: "Marcado", osId: "os-9" },
              ]
            : null,
        totalDaAgendaHoje: veAgenda ? 4 : 0,
        radar: veRadar ? { disponivel: true, motivo: null, novasHoje: 12, matchesHoje: 3, naFila: 18 } : null,
        integracoesComErro: canByMatrix(papel, "integracoes.ver")
            ? [{ provider: "uazapi", nome: "WhatsApp (uazapi)", detalhe: "sessão desconectada", desdeQuando: "2026-12-07T09:00:00Z" }]
            : null,
        firstRun: veConfig
            ? {
                  itens: [
                      { chave: "oficina", rotulo: "Dados da oficina (CNPJ, telefone, endereço)", feito: true, link: "/configuracoes" },
                      { chave: "logo", rotulo: "Logo no orçamento e nas páginas do cliente", feito: false, link: "/configuracoes" },
                      { chave: "whatsapp", rotulo: "WhatsApp conectado", feito: false, link: "/integracoes" },
                  ],
                  feitos: 1,
                  total: 3,
              }
            : null,
        meuDia: soAsProprias
            ? [
                  { id: "os-1", numero: 1234, status: "InProgress", statusRotulo: "Em execução", placa: "ABC1D23", veiculo: "Civic 2008", cliente: "Sidney Mota", queixa: "Barulho na frente ao passar em lombada", prazo: "2026-12-07T21:00:00Z", atrasada: false, clienteAguardando: true, pedidosDePecaAbertos: 1 },
                  { id: "os-2", numero: 1235, status: "WaitingParts", statusRotulo: "Aguardando peças", placa: null, veiculo: "Onix 2019", cliente: "Ana Lima", queixa: "Troca de pastilhas", prazo: null, atrasada: false, clienteAguardando: false, pedidosDePecaAbertos: 2 },
              ]
            : null,
        funilRadar:
            papel === "Sales"
                ? {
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
                          { chave: "exibidas", rotulo: "Exibidas", quantidade: 31 },
                          { chave: "matches", rotulo: "Match", quantidade: 12 },
                          { chave: "respondidas", rotulo: "Respondidas", quantidade: 7 },
                          { chave: "agendadas", rotulo: "Agendadas", quantidade: 4 },
                          { chave: "entregues", rotulo: "Entregues", quantidade: 3 },
                      ],
                      porUsuario: [{ usuarioId: "u-1", nome: "Carla Comercial", matches: 12, entregues: 3, receita: 3200 }],
                  }
                : null,
        osEmContato:
            papel === "Sales"
                ? [
                      { id: "os-7", numero: 1240, cliente: "Marcos Souza", veiculo: "HB20 2015", placa: "DEF2G34", criadaEm: "2026-12-05T12:00:00Z", tentativas: 1, origem: "Radar", origemRotulo: "Radar" },
                  ]
                : null,
        avisos: [],
        ...sobrepor,
    };
}

/** Renderiza a página com o cache já quente — é o que faz o conteúdo real ser exercitado. */
function renderizar(papel: UserRole, dados: Inicio | null) {
    sessao.papel = papel;

    const queryClient = new QueryClient({
        defaultOptions: { queries: { retry: false, staleTime: Infinity, gcTime: Infinity } },
    });
    if (dados) queryClient.setQueryData(relatoriosKeys.inicio(sessao.tenantId), dados);

    return renderToStaticMarkup(
        <QueryClientProvider client={queryClient}>
            <MemoryRouter initialEntries={["/"]}>
                <InicioPage />
            </MemoryRouter>
        </QueryClientProvider>,
    );
}

beforeEach(() => {
    sessao.papel = "Owner";
});

describe("Início · renderiza para cada papel sem lançar", () => {
    const papeis: UserRole[] = ["Owner", "Manager", "Receptionist", "Sales", "Mechanic", "MechanicAssistant", "Finance", "Stock"];

    it.each(papeis)("papel %s", (papel) => {
        const html = renderizar(papel, respostaDoInicio(papel));

        // Uma página que subiu tem cabeçalho e conteúdo; "em branco" é exatamente o que se procura.
        expect(html).toContain("<h1");
        expect(html.length).toBeGreaterThan(2000);
        expect(html).toContain("Bom dia");
    });

    it("renderiza carregando, sem dado nenhum no cache", () => {
        const html = renderizar("Owner", null);

        expect(html).toContain("Carregando o painel da oficina");
        // Esqueleto no lugar do conteúdo, nunca uma página vazia.
        expect(html).toContain("Carregando");
    });
});

describe("Início · o que cada papel VÊ", () => {
    it("Dono vê faturamento do dia, checklist de boas-vindas e banner de integração", () => {
        const html = renderizar("Owner", respostaDoInicio("Owner"));

        expect(html).toContain("Faturamento do dia");
        expect(html).toContain("1.289,90");
        expect(html).toContain("Primeiros passos");
        expect(html).toContain("WhatsApp (uazapi)");
        expect(html).toContain("Nova entrada");
    });

    it("mecânico vê Meu dia e NUNCA dinheiro", () => {
        const html = renderizar("Mechanic", respostaDoInicio("Mechanic"));

        expect(html).toContain("Meu dia");
        expect(html).toContain("Civic 2008");
        expect(html).toContain("Cliente aguardando");
        // O que não é dele não pode aparecer de jeito nenhum.
        expect(html).not.toContain("Faturamento do dia");
        expect(html).not.toContain("Primeiros passos");
        expect(html).not.toContain("WhatsApp (uazapi)");
        expect(html).not.toContain("mensagens não enviadas");
    });

    it("auxiliar vê a mesma tela do mecânico", () => {
        const html = renderizar("MechanicAssistant", respostaDoInicio("MechanicAssistant"));

        expect(html).toContain("Meu dia");
        expect(html).not.toContain("Faturamento do dia");
    });

    it("recepção vê a fila de atenção da oficina e a agenda, sem dinheiro", () => {
        const html = renderizar("Receptionist", respostaDoInicio("Receptionist"));

        expect(html).toContain("Precisa de atenção");
        expect(html).toContain("mensagens não enviadas");
        expect(html).toContain("Agenda de hoje");
        expect(html).toContain("08:00");
        expect(html).not.toContain("Faturamento do dia");
        expect(html).not.toContain("Primeiros passos");
    });

    it("comercial vê o funil do Radar e a fila de contatos dele", () => {
        const html = renderizar("Sales", respostaDoInicio("Sales"));

        expect(html).toContain("Funil do Radar");
        expect(html).toContain("Para ligar");
        expect(html).toContain("Marcos Souza");
        expect(html).not.toContain("Faturamento do dia");
    });

    it("financeiro vê dinheiro e não recebe agenda", () => {
        const html = renderizar("Finance", respostaDoInicio("Finance"));

        expect(html).toContain("Faturamento do dia");
        // `agenda.ver` é "—" para o Financeiro (REQUISITOS §3): o bloco vem nulo e o cartão não existe.
        expect(html).not.toContain("Agenda de hoje");
        expect(html).not.toContain("Nova entrada");
    });

    it("estoquista vê pátio e peças, sem Radar e sem dinheiro", () => {
        const html = renderizar("Stock", respostaDoInicio("Stock"));

        expect(html).toContain("Carros no pátio");
        expect(html).not.toContain("Faturamento do dia");
        expect(html).not.toContain("Ver sugestões");
    });
});

describe("Início · estados que não podem derrubar a tela", () => {
    it("Radar indisponível mostra o convite, e não zero", () => {
        const html = renderizar(
            "Owner",
            respostaDoInicio("Owner", {
                radar: { disponivel: false, motivo: "O Radar ainda não preparou sugestões nesta oficina.", novasHoje: 0, matchesHoje: 0, naFila: 0 },
            }),
        );

        expect(html).toContain("Abrir o Radar");
        expect(html).toContain("ainda não preparou sugestões");
        // Sem contadores: zero seria "o Radar rodou e não achou nada", que é outra informação.
        expect(html).not.toContain("Novas hoje");
    });

    it("bloco que falhou aparece com o motivo, no lugar de sumir", () => {
        const html = renderizar(
            "Owner",
            respostaDoInicio("Owner", {
                atencao: [],
                avisos: [{ bloco: "atencao", motivo: "Não deu para calcular agora. Tente atualizar em instantes." }],
            }),
        );

        expect(html).toContain("Não deu para calcular");
        expect(html).toContain("Tente atualizar em instantes");
        // E a tela continua inteira: a agenda e o Radar seguem lá.
        expect(html).toContain("Agenda de hoje");
    });

    it("tudo vazio ainda monta a tela com os estados vazios explicando", () => {
        const html = renderizar(
            "Owner",
            respostaDoInicio("Owner", {
                atencao: [],
                agendaHoje: [],
                totalDaAgendaHoje: 0,
                integracoesComErro: [],
                firstRun: null,
                avisos: [],
            }),
        );

        expect(html).toContain("Nada pendente agora");
        expect(html).toContain("Nada marcado para hoje");
        expect(html).not.toContain("Primeiros passos");
    });

    it("mecânico sem OS atribuída vê o vazio com caminho para o pátio", () => {
        const html = renderizar("Mechanic", respostaDoInicio("Mechanic", { meuDia: [], atencao: [] }));

        expect(html).toContain("Nenhum carro seu no pátio");
        expect(html).toContain("Ver o pátio");
    });

    it("sem dinheiro no servidor o cartão de faturamento nem aparece", () => {
        const base = respostaDoInicio("Owner");
        const html = renderizar("Owner", {
            ...base,
            kpis: { ...base.kpis!, faturamentoDia: null, aReceber: null },
        });

        // `null` é "não sei": o cartão sai da faixa em vez de mostrar "R$ 0,00".
        expect(html).not.toContain("Faturamento do dia");
        expect(html).toContain("Carros no pátio");
    });
});
