// TESTE DE RENDER da tela do Radar.
//
// POR QUE ELE EXISTE: na onda passada a tela de Lembretes subiu EM BRANCO e nenhum teste pegou,
// porque os testes cobriam só rótulo e cliente de API. A causa foi um componente que LANÇA ao
// montar (um `Checkbox` do react-aria sem `slot` dentro de `Table`). Um teste de render é o único
// que denuncia isso antes de alguém abrir o navegador.
//
// Como se renderiza sem jsdom: `renderToStaticMarkup` do `react-dom/server`. Não há navegador aqui,
// então os efeitos não rodam — e é bom que seja assim: o que este arquivo garante é que a ÁRVORE
// MONTA e que o conteúdo que importa aparece no HTML. Qualquer `throw` em tempo de render (slot
// faltando, `undefined.algo`, hook fora de provider) vira teste vermelho.
import { StrictMode } from "react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { renderToStaticMarkup } from "react-dom/server";
import { MemoryRouter } from "react-router";
import { describe, expect, it } from "vitest";
import { RadarCard } from "@/components/features/radar/radar-card";
import { RadarListMode } from "@/components/features/radar/radar-list-mode";
import { RadarSidePanel } from "@/components/features/radar/radar-side-panel";
import { ReelsDeck } from "@/components/features/radar/reels-deck";
import type { CartaoDoRadar, DetalheDoRadar } from "@/lib/api/radar";
import { AuthProvider } from "@/lib/auth";
import RadarPage from "@/pages/radar/index";

function render(elemento: React.ReactElement) {
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    return renderToStaticMarkup(
        <StrictMode>
            <QueryClientProvider client={client}>
                <MemoryRouter initialEntries={["/radar"]}>{elemento}</MemoryRouter>
            </QueryClientProvider>
        </StrictMode>,
    );
}

const cartao: CartaoDoRadar = {
    id: "s-1",
    prioridade: "Critical",
    prioridadeRotulo: "Crítica",
    score: 436,
    veiculo: {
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
        imagemUrl: "/api/vehicles/preview/imagem?brand=Honda&model=Civic&year=2008",
        logoUrl: "/api/vehicles/brands/Honda/logo",
        categoria: "Car",
    },
    cliente: {
        id: "c-1",
        primeiroNome: "Sidney",
        nome: "Sidney Mota",
        temWhatsApp: true,
        consentimentoMarketing: true,
        ultimaVisitaEm: "2026-03-14",
        totalOs: 4,
    },
    headline: "Civic 2008 de Sidney: pastilhas vencidas e hora do óleo",
    body: "Pastilhas de freio vencidas pelo plano preventivo (20/11/2025). Medir espessura e conferir disco.",
    messagePreview: "Oi Sidney, aqui é da Maré Auto. As pastilhas do seu Civic 2008 passaram do ponto. Quer agendar?",
    sinais: [
        {
            code: "brake_pads_overdue",
            priority: "Critical",
            priorityRotulo: "Crítica",
            label: "Pastilhas de freio vencidas",
            detail: "137.800 km em 20/11/2025 · vencido por 400 km",
            sourceEntityType: "MaintenancePlan",
            sourceEntityId: "p-1",
            sourceDate: "2025-11-20",
            sourceLabel: "Pastilhas de freio",
            origemRotulo: "Plano preventivo",
            maintenanceTypeId: "t-1",
            sinalRotulo: "Pastilhas de freio vencidas",
        },
        {
            code: "oil_overdue",
            priority: "High",
            priorityRotulo: "Alta",
            label: "Último óleo há 13 meses",
            detail: "136.500 km em 07/11/2025",
            sourceEntityType: "MaintenancePlan",
            sourceEntityId: "p-2",
            sourceDate: "2025-11-07",
            sourceLabel: "Troca de óleo e filtro",
            origemRotulo: "Plano preventivo",
            maintenanceTypeId: "t-2",
            sinalRotulo: "Óleo vencido",
        },
    ],
    servicosSugeridos: [{ id: "srv-1", nome: "Troca de pastilhas", preco: 420 }],
    kmEstimado: 148200,
    kmEhEstimado: true,
    enviavel: true,
    motivoNaoEnviavel: null,
    iaFallback: true,
    expiraEm: "2026-12-14T03:00:00Z",
    puladaPorMim: false,
    exibicoes: 0,
};

const detalhe: DetalheDoRadar = {
    cartao,
    ultimasOs: [
        { id: "o-1", numero: 1180, status: "Delivered", statusRotulo: "Entregue", entregueEm: "2026-03-14", km: 137800, total: 489.9, resumo: "Revisão" },
    ],
    plano: [
        {
            id: "p-1",
            tipo: "Pastilhas de freio",
            status: "Overdue",
            statusRotulo: "Vencida",
            ultimaEm: "2025-11-20",
            ultimoKm: 137800,
            proximaEm: null,
            proximoKm: 147800,
        },
    ],
    mensagens: [{ id: "m-1", evento: "radar.matched", corpo: "Oi Sidney…", status: "Sent", enviadaEm: "2026-10-02T12:00:00Z" }],
    sugestoesAnteriores: [
        {
            id: "s-0",
            prioridade: "Medium",
            status: "Expired",
            statusRotulo: "Expirada",
            headline: "Civic 2008 de Sidney: alinhamento",
            geradaEm: "2026-09-01T03:00:00Z",
            decididaEm: null,
            motivo: null,
        },
    ],
};

describe("tela do Radar", () => {
    it("monta sem lançar e mostra o esqueleto enquanto não há dados", () => {
        // Sem sessão a consulta fica desligada e `data` é undefined: a tela TEM de mostrar o
        // esqueleto em vez de estourar ao ler `dados.totalHoje`.
        const html = render(
            <AuthProvider>
                <RadarPage />
            </AuthProvider>,
        );

        expect(html).toContain("Carregando");
        expect(html.length).toBeGreaterThan(200);
    });
});

describe("RadarCard", () => {
    it("mostra headline, veículo, cliente, placa e os dois botões de decisão", () => {
        const html = render(<RadarCard cartao={cartao} />);

        expect(html).toContain("Civic 2008 de Sidney");
        expect(html).toContain("ABC-1D23");
        expect(html).toContain("Sidney Mota");
        expect(html).toContain("Crítica");
        // Km projetado aparece com "cerca de" (é projeção, não leitura).
        expect(html).toContain("cerca de");
        expect(html).toContain("Pular");
        expect(html).toContain("Match");
        // Adiar, Não se aplica e Ver veículo vivem num menu "⋮" desde 07/12/2026: o menu FECHADO não
        // renderiza os itens, então o que se mede aqui é o gatilho.
        expect(html).toContain("Mais ações desta sugestão");
    });

    it("usa o degradê do Radar na headline e no botão de Match", () => {
        const html = render(<RadarCard cartao={cartao} ativo />);

        expect(html).toContain("text-radar");
        expect(html).toContain("bg-radar");
        expect(html).toContain("glow-radar");
    });

    it("mostra os chips de evidência com o fato de cada sinal", () => {
        const html = render(<RadarCard cartao={cartao} />);

        expect(html).toContain("Pastilhas de freio vencidas");
        expect(html).toContain("Último óleo há 13 meses");
    });

    it("mostra o chip de sugestão automática quando o texto veio do fallback", () => {
        const html = render(<RadarCard cartao={cartao} />);
        expect(html).toContain("Sugestão automática");
    });

    // TRÊS tarjas, porque mandam a recepção para lugares diferentes — e quem decide qual é o
    // SERVIDOR (`motivoNaoEnviavel`). A tela já decidiu isto sozinha por `temWhatsApp`, que nasce
    // `true` no cadastro, e acusava cliente sem telefone de "não querer mensagens".
    it("cliente sem telefone nenhum diz 'Sem contato', não 'Não quer mensagens'", () => {
        const semContato = { ...cartao, enviavel: false, motivoNaoEnviavel: "sem_contato" as const };
        const html = render(<RadarCard cartao={semContato} />);

        expect(html).toContain("Registrar contato");
        expect(html).toContain("Sem contato");
        // A acusação só aparece quando o cliente de fato recusou.
        expect(html).not.toContain("Não quer mensagens");
    });

    it("telefone que não é WhatsApp fala do cadastro", () => {
        const semZap = { ...cartao, enviavel: false, motivoNaoEnviavel: "sem_whatsapp" as const };
        const html = render(<RadarCard cartao={semZap} />);

        expect(html).toContain("Registrar contato");
        expect(html).toContain("Sem WhatsApp");
        expect(html).not.toContain(">Match<");
    });

    it("cliente que PEDIU para não receber tem tarja própria", () => {
        const semOptIn = { ...cartao, enviavel: false, motivoNaoEnviavel: "sem_autorizacao" as const };
        const html = render(<RadarCard cartao={semOptIn} />);

        expect(html).toContain("Não quer mensagens");
        // Dizer "sem WhatsApp" aqui mandaria alguém corrigir um telefone que já está certo.
        expect(html).not.toContain("Sem WhatsApp");
    });

    it("sem motivo do servidor, nenhuma tarja é inventada", () => {
        const html = render(<RadarCard cartao={{ ...cartao, enviavel: false, motivoNaoEnviavel: null }} />);

        expect(html).toContain("Registrar contato");
        expect(html).not.toContain("Sem contato");
        expect(html).not.toContain("Não quer mensagens");
    });

    // ── Descrição de uma linha + foco ──────────────────────────────────────
    //
    // O pedido do dono: no deck a descrição disputava altura com os chips e as tarjas e sobrava
    // cortada. Agora é UMA linha com "Ver mais", e o texto inteiro vive no foco — onde os chips e
    // as tarjas saem do cartão e vão para as laterais.

    it("no deck a descrição fica em UMA linha, com 'Ver mais'", () => {
        const html = render(<RadarCard cartao={cartao} onAbrirFoco={() => {}} />);

        expect(html).toContain("line-clamp-1");
        expect(html).toContain("Ver mais");
        // Três linhas era o desenho antigo.
        expect(html).not.toContain("line-clamp-3");
    });

    /** Só as classes do `<article>` — o `cursor-pointer` dos botões internos não conta. */
    function classesDoCartao(html: string) {
        return /<article[^>]*class="([^"]*)"/.exec(html)?.[1] ?? "";
    }

    it("sem quem abrir o foco, o cartão não finge ser clicável nem oferece 'Ver mais'", () => {
        const html = render(<RadarCard cartao={cartao} />);

        expect(classesDoCartao(html)).not.toContain("cursor-pointer");
        expect(html).not.toContain("Ver mais");
    });

    it("com foco disponível, o cartão inteiro vira alvo de clique", () => {
        const html = render(<RadarCard cartao={cartao} onAbrirFoco={() => {}} />);

        expect(classesDoCartao(html)).toContain("cursor-pointer");
    });
    it("no foco a descrição aparece inteira e os chips/tarjas saem do cartão", () => {
        const html = render(<RadarCard cartao={cartao} expandido onAbrirFoco={() => {}} />);

        expect(html).toContain(cartao.body);
        expect(html).not.toContain("line-clamp-1");
        expect(html).not.toContain("Ver mais");
        // O chip de evidência e a tarja de "Sugestão automática" são das laterais agora.
        expect(html).not.toContain("Sugestão automática");
        // Pelo `aria-label` do chip, e não pelo rótulo dele: o texto "Pastilhas de freio vencidas"
        // também aparece DENTRO da descrição, então procurar o rótulo testaria a coisa errada.
        expect(html).not.toContain("Ver de onde veio");
        // Mas o cartão continua sendo o cartão: foto, headline e as ações.
        expect(html).toContain(cartao.headline);
        expect(html).toContain("Pular");
    });

    it("Pular e Match têm a MESMA altura e larguras diferentes", () => {
        // Pedido do dono em 07/12/2026: o Match tinha 64 px contra 56 do Pular e a dupla parecia
        // desalinhada. Mesma altura, largura diferente — a hierarquia fica na LARGURA (`flex-[1.4]`
        // contra `flex-1`), no degradê do Radar e no brilho, não na altura.
        const html = render(<RadarCard cartao={cartao} />);
        const classes = [...html.matchAll(/class="([^"]*)"/g)].map((m) => m[1]);

        // `flex-1` sozinho também casa com o `<div>` do corpo do card: o que identifica o botão é o
        // par flex-1 + min-h.
        const pular = classes.find((c) => c.includes("flex-1") && c.includes("min-h-1"));
        const match = classes.find((c) => c.includes("flex-[1.4]"));

        expect(pular).toContain("min-h-14");
        expect(match).toContain("min-h-14");
        // E o Match continua mais largo e com o degradê.
        expect(match).toContain("bg-radar");
        expect(html).not.toContain("min-h-16");

        // `min-h` igual não basta para a altura ficar igual SEMPRE: quando o cliente não tem
        // WhatsApp o rótulo vira "Registrar contato", que em tela de celular quebra em duas linhas
        // e levanta só o Match. O `h-max` do botão base ignora o `items-stretch` do rodapé, então o
        // `h-auto!` é o que devolve o controle da altura à linha — medido em 326 px (o cartão
        // dentro de uma tela de 390): 64/64/64 contra 56/64/56 sem ele.
        expect(pular).toContain("h-auto!");
        expect(match).toContain("h-auto!");

        // E `min-w-0` nos dois é o que deixa a linha ENCOLHER. Sem isso o rótulo longo empurra a
        // largura do botão e a linha estoura o cartão a 390 px — era o que acontecia ao somar o
        // menu de 44 px à dupla, que antes cabia por 10 px.
        expect(pular).toContain("min-w-0");
        expect(match).toContain("min-w-0");
    });

    it("o rodapé é UMA linha: as ações menos usadas ficam no menu", () => {
        // Eram duas linhas, e a de baixo tirava altura da foto e da descrição por três ações que
        // quase ninguém toca.
        const html = render(<RadarCard cartao={cartao} />);

        expect(html).toContain("Mais ações desta sugestão");
        // Os itens só existem com o menu ABERTO — se aparecessem aqui, estariam fora do menu.
        expect(html).not.toContain("Não se aplica");
        expect(html).not.toContain("Ver veículo");
    });
    it("o rodapé de ações é o mesmo no foco — dá para dar Match e abrir o menu de lá", () => {
        const html = render(<RadarCard cartao={cartao} expandido />);

        expect(html).toContain("Match");
        expect(html).toContain("Pular");
        expect(html).toContain("Mais ações desta sugestão");
    });

    it("mostra o texto de sucesso no lugar dos botões depois do Match", () => {
        const html = render(<RadarCard cartao={cartao} sucesso="Enviado para Sidney · OS #1234 em Contato" />);

        expect(html).toContain("OS #1234 em Contato");
        expect(html).not.toContain("Pular");
    });

    it("sem veículo e sem cliente ainda monta (dado incompleto não derruba o deck)", () => {
        const html = render(<RadarCard cartao={{ ...cartao, veiculo: null, cliente: null, sinais: [], servicosSugeridos: [] }} />);

        expect(html).toContain(cartao.headline);
        expect(html).toContain("Sem placa");
    });

    it("na variante lista o card cresce até o fim e a ação fica no rodapé (CONTEXTO §5.4)", () => {
        const html = render(<RadarCard cartao={cartao} variante="lista" />);

        expect(html).toContain("h-full");
        expect(html).toContain("mt-auto");
    });
});

describe("modo lista", () => {
    it("renderiza um card por sugestão", () => {
        const html = render(
            <RadarListMode
                cartoes={[cartao, { ...cartao, id: "s-2", headline: "Gol 2015 de Marina: revisão vencida" }]}
                onMatch={() => {}}
                onPular={() => {}}
                onAdiar={() => {}}
                onNaoSeAplica={() => {}}
                onVerVeiculo={() => {}}
            />,
        );

        expect(html).toContain("Civic 2008 de Sidney");
        expect(html).toContain("Gol 2015 de Marina");
    });

    it("lista vazia não quebra", () => {
        const html = render(
            <RadarListMode cartoes={[]} onMatch={() => {}} onPular={() => {}} onAdiar={() => {}} onNaoSeAplica={() => {}} onVerVeiculo={() => {}} />,
        );

        expect(html).toContain("<ul");
    });
});

describe("deck", () => {
    it("empilha os cartões com encaixe e pré-carrega as próximas imagens", () => {
        const cartoes = [cartao, { ...cartao, id: "s-2" }, { ...cartao, id: "s-3" }, { ...cartao, id: "s-4" }];

        const html = render(
            <ReelsDeck cartoes={cartoes} ativo={0} onAtivoChange={() => {}}>
                {(c) => <RadarCard cartao={c} />}
            </ReelsDeck>,
        );

        expect(html).toContain("snap-y");
        expect(html).toContain("snap-mandatory");
        expect(html).toContain('data-indice="0"');
        expect(html).toContain('data-indice="3"');
        expect(html).toContain('rel="preload"');
    });
});

describe("painel lateral", () => {
    it("mostra as abas e o histórico do veículo", () => {
        const html = render(<RadarSidePanel cartao={cartao} detalhe={detalhe} carregando={false} />);

        expect(html).toContain("Veículo");
        expect(html).toContain("Histórico");
        expect(html).toContain("Evidências");
        expect(html).toContain("Civic Sed. LXL 1.8 Flex");
        expect(html).toContain("Pastilhas de freio");
    });

    it("sem detalhe carregado ainda monta (carregando ou API fora)", () => {
        const html = render(<RadarSidePanel cartao={cartao} detalhe={null} carregando={false} />);

        expect(html).toContain("Sem plano calculado");
    });
});
