// `ChipGroup` ganhou lógica (`maxVisible`), e ela existe por um defeito que o dono reportou duas
// vezes: lista de chips numa fila ROLÁVEL esconde as últimas opções atrás da borda, e ninguém rola
// um campo que parece terminado. Aconteceu com as cores (11 chips) e com as queixas comuns (16, até
// 20 configuráveis) — a recepção via quatro e achava que eram quatro.
//
// Quebrar tudo também não resolve sozinho: 16 chips de 44 px em 390 px dão umas seis linhas e
// empurram o campo obrigatório para fora da tela. Daí o "+N mais".
import { renderToStaticMarkup } from "react-dom/server";
import { describe, expect, it } from "vitest";
import { ChipGroup, type ChipOption } from "@/components/shared/chip-group";

const DEZESSEIS: ChipOption[] = Array.from({ length: 16 }, (_, i) => ({ id: `c${i}`, label: `Queixa ${i}` }));

function render(elemento: React.ReactElement) {
    return renderToStaticMarkup(elemento);
}

describe("ChipGroup", () => {
    it("sem `maxVisible` mostra tudo e quebra linha por padrão", () => {
        const html = render(<ChipGroup aria-label="Queixas" options={DEZESSEIS} value={null} onChange={() => {}} />);

        expect(html).toContain("Queixa 15");
        expect(html).toContain("flex-wrap");
        expect(html).not.toContain("overflow-x-auto");
        expect(html).not.toContain("mais");
    });

    it("`scroll` troca a quebra por rolagem horizontal", () => {
        const html = render(<ChipGroup aria-label="Dias" options={DEZESSEIS} value={null} onChange={() => {}} scroll />);

        expect(html).toContain("overflow-x-auto");
        expect(html).not.toContain("flex-wrap");
    });

    it("`maxVisible` corta a lista e oferece '+N mais' com a conta certa", () => {
        const html = render(<ChipGroup aria-label="Queixas" options={DEZESSEIS} value={null} onChange={() => {}} maxVisible={8} />);

        expect(html).toContain("Queixa 7");
        expect(html).not.toContain("Queixa 8");
        expect(html).toContain("+8 mais");
    });

    it("lista menor que o teto não ganha botão nenhum", () => {
        const html = render(<ChipGroup aria-label="Cores" options={DEZESSEIS.slice(0, 5)} value={null} onChange={() => {}} maxVisible={8} />);

        expect(html).toContain("Queixa 4");
        expect(html).not.toContain("mais");
    });

    it("chip ESCOLHIDO fora do corte abre a lista inteira", () => {
        // Senão a escolha da pessoa desaparece da tela quando ela volta ao passo — e parece que o
        // sistema perdeu o que ela marcou.
        const html = render(<ChipGroup aria-label="Queixas" options={DEZESSEIS} value="c14" onChange={() => {}} maxVisible={8} />);

        expect(html).toContain("Queixa 14");
        expect(html).not.toContain("mais");
    });

    it("em seleção múltipla vale o mesmo para qualquer um dos escolhidos", () => {
        const html = render(<ChipGroup aria-label="Serviços" multiple options={DEZESSEIS} value={["c1", "c12"]} onChange={() => {}} maxVisible={8} />);

        expect(html).toContain("Queixa 12");
        expect(html).not.toContain("mais");
    });

    it("o alvo de toque fica em 44 px no tamanho padrão", () => {
        // A oficina usa isto no celular, com a mão suja de graxa: `min-h-11` = 44 px. `sm` (36 px)
        // existe só para lugares onde o chip não é o alvo principal.
        const html = render(<ChipGroup aria-label="Queixas" options={DEZESSEIS} value={null} onChange={() => {}} maxVisible={8} />);

        expect(html).toContain("min-h-11");
        expect(html).not.toContain("min-h-9");
    });
});
