// TESTE DE RENDER das duas telas novas do link público de agendamento (AGE-06):
// `/configuracoes/link-agendamento` (a seção das Configurações) e `/p/agendar/:token` (a página que
// o cliente abre no celular).
//
// POR QUE ELE EXISTE: uma tela já subiu EM BRANCO neste projeto e nenhum teste de rótulo pegou,
// porque a causa era um componente que LANÇA ao montar (um `Checkbox` do react-aria sem `slot`
// dentro de `Table`). `renderToStaticMarkup` é o único teste que denuncia isso antes de alguém
// abrir o navegador: qualquer `throw` em tempo de render — slot faltando, `undefined.algo`, hook
// fora de provider — vira teste vermelho aqui.
//
// Sem jsdom e sem efeitos: o que este arquivo garante é que a ÁRVORE MONTA e que o conteúdo que
// importa aparece no HTML. As duas telas são renderizadas SEM dado carregado de propósito — é o
// primeiro frame real, e é nele que uma tela em branco aparece.
import { StrictMode } from "react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { renderToStaticMarkup } from "react-dom/server";
import { MemoryRouter } from "react-router";
import { describe, expect, it } from "vitest";
import { LinkPublicoAtalho, LinkPublicoPanel } from "@/components/features/agenda/link-publico-panel";
import { AuthProvider } from "@/lib/auth";
import LinkPublicoPage from "@/pages/agenda/link-publico";
import AgendarPublicoPage from "@/pages/public/agendar";

function render(elemento: React.ReactElement, rota = "/configuracoes/link-agendamento") {
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    return renderToStaticMarkup(
        <StrictMode>
            <QueryClientProvider client={client}>
                <MemoryRouter initialEntries={[rota]}>{elemento}</MemoryRouter>
            </QueryClientProvider>
        </StrictMode>,
    );
}

describe("Configurações › Link de agendamento", () => {
    it("monta a página inteira sem sessão e sem dados (o primeiro frame não pode ser branco)", () => {
        const html = render(
            <AuthProvider>
                <LinkPublicoPage />
            </AuthProvider>,
        );

        expect(html).toContain("Link de agendamento");
        expect(html).toContain("marcar horário sozinho");
        // Volta para as Configurações: a seção é filha delas, não uma ilha.
        expect(html).toContain("/configuracoes");
        expect(html.length).toBeGreaterThan(400);
    });

    it("o painel sem dados carregados mostra o esqueleto em vez de estourar", () => {
        const html = render(
            <AuthProvider>
                <LinkPublicoPanel />
            </AuthProvider>,
        );

        expect(html.length).toBeGreaterThan(100);
        // `apoio!` só é lido depois de `consulta.data`: sem dado a tela para no esqueleto.
        expect(html).not.toContain("Para onde avisar");
    });

    it("o atalho do cabeçalho da Agenda aponta para a seção", () => {
        const html = render(<LinkPublicoAtalho />);

        expect(html).toContain("/configuracoes/link-agendamento");
        expect(html).toContain("Link de agendamento");
    });
});

describe("/p/agendar/:token", () => {
    it("monta sem sessão, sem token válido e sem dado (é o caminho de quem cola o link errado)", () => {
        const html = render(<AgendarPublicoPage />, "/p/agendar/token-qualquer");

        // Casca da página pública: nome da oficina no topo, nada de menu nem de app.
        expect(html).toContain("Maré Auto");
        expect(html).toContain("min-h-dvh");
        expect(html.length).toBeGreaterThan(200);
    });

    it("a casca é mobile primeiro: coluna única com largura máxima e gutter de 16 px", () => {
        const html = render(<AgendarPublicoPage />, "/p/agendar/token-qualquer");

        expect(html).toContain("max-w-md");
        expect(html).toContain("px-4");
    });
});
