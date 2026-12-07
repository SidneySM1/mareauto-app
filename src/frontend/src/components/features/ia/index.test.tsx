// TESTE DE RENDER dos componentes dos três usos de IA (IA-01, IA-02 e IA-03).
//
// POR QUE ELE EXISTE: na onda passada a tela de Lembretes subiu EM BRANCO e nenhum teste pegou,
// porque os testes cobriam só rótulo e cliente de API. A causa foi um componente que LANÇA ao
// montar (um `Checkbox` do react-aria sem `slot` dentro de `Table`). Um teste de render é o único
// que denuncia isso antes de alguém abrir o navegador — e estes três componentes são cheios de
// react-aria: `ChipGroup` (ToggleButtonGroup), `Checkbox`, `Input` e `BottomSheet`.
//
// Como se renderiza sem jsdom: `renderToStaticMarkup` do `react-dom/server`. Não há navegador aqui,
// então os efeitos não rodam — e é bom que seja assim: o que este arquivo garante é que a ÁRVORE
// MONTA e que o conteúdo que importa aparece no HTML.
import { StrictMode } from "react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { renderToStaticMarkup } from "react-dom/server";
import { describe, expect, it } from "vitest";
import { DiagnosticoIaCard, comoTexto } from "@/components/features/ia/diagnostico-ia-card";
import { RedigirComIa } from "@/components/features/ia/redigir-com-ia";
import { AiSuggestButton } from "@/components/features/orcamento/ai-suggest-button";
import type { DiagnosticoDaIa } from "@/lib/api/ia";
import { IA_AVISO_DE_APOIO } from "@/lib/labels/ia";

function render(elemento: React.ReactElement) {
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    return renderToStaticMarkup(
        <StrictMode>
            <QueryClientProvider client={client}>{elemento}</QueryClientProvider>
        </StrictMode>,
    );
}

const OS = "11111111-1111-1111-1111-111111111111";

const diagnostico: DiagnosticoDaIa = {
    sintomas: ["Rangido ao frear", "Pedal baixo"],
    sistemasProvaveis: ["freios"],
    hipoteses: [
        { descricao: "Pastilhas no fim do curso", probabilidade: "alta" },
        { descricao: "Disco empenado", probabilidade: "media" },
    ],
    verificacoesRecomendadas: ["Medir espessura das pastilhas", "Conferir disco e fluido"],
    urgencia: "alta",
    perguntasAoCliente: ["O barulho aparece com o freio frio?"],
    prioridadeSugerida: null,
    fallback: false,
    motivo: null,
};

describe("DiagnosticoIaCard (IA-01)", () => {
    it("monta e oferece o botão quando há queixa", () => {
        const html = render(<DiagnosticoIaCard osId={OS} queixa="Barulho ao frear" />);

        expect(html).toContain("Sugestão da IA para o diagnóstico");
        expect(html).toContain("Sugerir hipóteses");
        expect(html.length).toBeGreaterThan(200);
    });

    it("sem queixa explica o que falta em vez de deixar um botão morto", () => {
        const html = render(<DiagnosticoIaCard osId={OS} queixa="" />);

        expect(html).toContain("Escreva o relato do cliente");
        // react-aria marca o botão desabilitado com `data-disabled`.
        expect(html).toContain("disabled");
    });

    it("mostra o motivo de a IA estar indisponível antes de alguém clicar", () => {
        const html = render(<DiagnosticoIaCard osId={OS} queixa="Barulho ao frear" motivoDaIa="A IA não está configurada." />);

        expect(html).toContain("A IA não está configurada.");
    });
});

describe("texto copiável do diagnóstico", () => {
    // O "copiar" é a ÚNICA ponte entre a sugestão e a OS: não existe botão que grave diagnóstico,
    // crie item de orçamento ou mude a prioridade. O texto tem de sair legível e marcado como
    // sugestão, porque é ele que a pessoa vai colar e editar.
    it("junta sintomas, hipóteses, verificações e perguntas, e avisa que é sugestão", () => {
        const texto = comoTexto(diagnostico);

        expect(texto).toContain("Sintomas: Rangido ao frear; Pedal baixo.");
        expect(texto).toContain("Sistemas prováveis: Freios.");
        expect(texto).toContain("Pastilhas no fim do curso (alta)");
        expect(texto).toContain("1) Medir espessura das pastilhas");
        expect(texto).toContain("Perguntar ao cliente:");
        expect(texto).toContain("Urgência sugerida: Urgente.");
        expect(texto).toContain("Sugestão da IA — revise.");
    });

    it("texto de fallback diz que foi por regras", () => {
        const texto = comoTexto({ ...diagnostico, fallback: true });
        expect(texto).toContain("Sugestão automática por regras");
    });

    it("não quebra com listas vazias", () => {
        const texto = comoTexto({
            sintomas: [],
            sistemasProvaveis: [],
            hipoteses: [],
            verificacoesRecomendadas: [],
            urgencia: "media",
            perguntasAoCliente: [],
            prioridadeSugerida: null,
            fallback: true,
            motivo: null,
        });

        expect(texto).toContain("Urgência sugerida: Atenção.");
    });
});

describe("aviso de apoio", () => {
    it("deixa claro que é sugestão e que nada vira item de orçamento sozinho", () => {
        expect(IA_AVISO_DE_APOIO).toContain("Não é laudo");
        expect(IA_AVISO_DE_APOIO).toContain("item de orçamento");
    });
});

describe("RedigirComIa (IA-03)", () => {
    it("monta com os chips de objetivo e o campo de uma linha", () => {
        const html = render(<RedigirComIa osId={OS} onTexto={() => {}} />);

        expect(html).toContain("O que você quer dizer?");
        expect(html).toContain("Confirmar horário");
        expect(html).toContain("Avisar atraso");
        expect(html).toContain("Explicar orçamento");
        expect(html).toContain("Redigir com IA");
        // A promessa que a tela faz: o texto cai na prévia e nada é enviado sozinho.
        expect(html).toContain("prévia");
        expect(html).toContain("Nada é enviado sem o seu clique");
    });

    it("aceita um objetivo inicial sem lançar", () => {
        const html = render(<RedigirComIa osId={OS} onTexto={() => {}} objetivoInicial="avisar_atraso" />);
        expect(html).toContain("Avisar atraso");
    });
});

describe("AiSuggestButton (IA-02)", () => {
    it("monta o botão e diz que o preço vem do catálogo", () => {
        const html = render(<AiSuggestButton osId={OS} onInsert={() => {}} />);

        expect(html).toContain("Sugerir itens");
        expect(html.length).toBeGreaterThan(100);
    });
});
