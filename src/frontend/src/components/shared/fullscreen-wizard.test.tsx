// Este arquivo existe por causa de um defeito que derrubou OS TRÊS FLUXOS PRINCIPAIS do sistema e
// passou por build, `tsc` e 797 testes sem acender nada.
//
// O que aconteceu: `FullscreenWizard` renderizava `{footer ?? <StepFooter>…botões…</StepFooter>}`.
// Quem passasse `footer` (um aviso de offline, um erro) perdia os botões Continuar/Concluir — e
// `canNext`, `nextLabel`, `finishLabel` e `isLoading` continuavam sendo passados e ignorados em
// silêncio. Na nova entrada o `footer` nunca era vazio: **não dava para criar uma OS pela tela**.
// No check-in e na entrega o botão sumia só quando havia erro, ou seja, exatamente quando a pessoa
// precisava dele.
//
// Nenhum teste pegou porque todos verificavam o CONTEÚDO do passo, e nenhum perguntava a coisa mais
// básica de um wizard: "tem como avançar?".
import { renderToStaticMarkup } from "react-dom/server";
import { MemoryRouter } from "react-router";
import { describe, expect, it } from "vitest";
import { FullscreenWizard, type WizardStep } from "@/components/shared/fullscreen-wizard";

const PASSOS: WizardStep[] = [
    { key: "veiculo", label: "Veículo" },
    { key: "cliente", label: "Cliente" },
    { key: "fotos", label: "Fotos", optional: true },
];

function render(elemento: React.ReactElement) {
    return renderToStaticMarkup(<MemoryRouter>{elemento}</MemoryRouter>);
}

function wizard(props: Partial<React.ComponentProps<typeof FullscreenWizard>> = {}) {
    return render(
        <FullscreenWizard
            steps={PASSOS}
            current={props.current ?? 0}
            onNext={() => {}}
            onBack={() => {}}
            onClose={() => {}}
            nextLabel="Continuar"
            finishLabel="Criar OS"
            {...props}
        >
            <p>miolo do passo</p>
        </FullscreenWizard>,
    );
}

describe("FullscreenWizard — o botão de avançar existe SEMPRE", () => {
    it("sem footer do chamador, mostra o botão do passo", () => {
        expect(wizard()).toContain("Continuar");
    });

    it("COM footer do chamador, o botão continua lá — o aviso entra ACIMA dele", () => {
        const html = wizard({ footer: <p>Você está offline.</p> });

        expect(html).toContain("Você está offline.");
        expect(html).toContain("Continuar");
        // A ordem importa: aviso primeiro, botão depois (o botão fica encostado na borda de baixo).
        expect(html.indexOf("Você está offline.")).toBeLessThan(html.indexOf("Continuar"));
    });

    it("com ERRO no footer o botão continua lá — era o caso em que ele sumia", () => {
        const html = wizard({ footer: <p role="alert">Não deu para salvar.</p> });

        expect(html).toContain("Não deu para salvar.");
        expect(html).toContain("Continuar");
    });

    it("no último passo o rótulo é o de concluir, mesmo com footer", () => {
        const html = wizard({ current: 2, footer: <p>aviso</p> });

        expect(html).toContain("Criar OS");
        expect(html).not.toContain("Continuar");
    });

    it("`canNext: false` DESABILITA o botão em vez de esconder", () => {
        // Botão que desaparece não ensina nada; botão desabilitado mostra onde é a saída e o
        // chamador explica o que falta no texto do footer.
        const html = wizard({ canNext: false, footer: <p>Falta: placa.</p> });

        expect(html).toContain("Continuar");
        expect(html).toContain("disabled");
        expect(html).toContain("Falta: placa.");
    });

    it("passo opcional com onSkip mostra Pular ao lado, sem comer o Continuar", () => {
        const html = wizard({ current: 2, onSkip: () => {}, footer: <p>aviso</p> });

        expect(html).toContain("Pular");
        expect(html).toContain("Criar OS");
    });
});
