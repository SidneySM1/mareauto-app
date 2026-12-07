// O que a TELA diz sobre de onde veio o percentual (NIVEIS §1.4 e §3.3).
//
// TESTE DE RENDER: a suíte roda em Node sem DOM, então o componente é renderizado com
// `renderToStaticMarkup` e o HTML é inspecionado. O que está travado aqui é a parte que não pode
// faltar: desconto que aparece na conta sem dizer de onde veio é lido como erro de cálculo, e aí
// alguém apaga o desconto que o nível do cliente concedeu.
import { renderToStaticMarkup } from "react-dom/server";
import { describe, expect, it } from "vitest";
import type { DescontoDoNivel, TotaisDoOrcamento } from "@/lib/api/orcamento";
import { DescontoDoOrcamento } from "./orcamento";

const html = (node: React.ReactNode) => renderToStaticMarkup(node);

function totais(extra: Partial<TotaisDoOrcamento> = {}): TotaisDoOrcamento {
    return {
        maoDeObra: 189.9,
        pecas: 0,
        taxas: 0,
        terceiros: 0,
        descontos: 0,
        total: 189.9,
        aprovado: 0,
        bruto: 189.9,
        percentualDesconto: 0,
        limiteDescontoPercent: 10,
        descontoAcimaDoLimite: false,
        limiteDescontoDaOficina: 10,
        limiteDescontoDoNivel: null,
        limiteDescontoFonte: "oficina",
        ...extra,
    };
}

function doNivel(extra: Partial<DescontoDoNivel> = {}): DescontoDoNivel {
    return {
        percentual: 10,
        fonte: "degrau",
        fonteRotulo: "nível do cliente",
        percentualAtual: 0,
        percentualEfetivo: 10,
        jaAtendido: false,
        ...extra,
    };
}

describe("desconto do nível no cartão de desconto", () => {
    it("com o módulo desligado o cartão é o de hoje: nenhuma frase sobre nível", () => {
        const saida = html(<DescontoDoOrcamento erro={null} onAplicar={() => {}} doNivel={null} limite={totais()} />);

        expect(saida).toContain("Desconto do orçamento");
        expect(saida).not.toContain("concede");
        expect(saida).not.toContain("seu nível");
    });

    it("mostra o percentual, a fonte e o botão de aplicar", () => {
        const saida = html(<DescontoDoOrcamento erro={null} onAplicar={() => {}} doNivel={doNivel()} onAplicarDoNivel={() => {}} limite={totais()} />);

        expect(saida).toContain("nível do cliente");
        expect(saida).toContain("10 %");
        expect(saida).toContain("o maior vence");
        expect(saida).toContain("Aplicar 10 %");
    });

    it("quando o manual já é maior, explica o maior-vence e não oferece aplicar", () => {
        const saida = html(
            <DescontoDoOrcamento
                erro={null}
                onAplicar={() => {}}
                doNivel={doNivel({ percentualAtual: 20, percentualEfetivo: 20, jaAtendido: true })}
                onAplicarDoNivel={() => {}}
                limite={totais({ percentualDesconto: 20 })}
            />,
        );

        expect(saida).toContain("O desconto já aplicado (20 %) é maior: o maior vence.");
        expect(saida).not.toContain("Aplicar 10 %");
    });

    it("a marca Cliente+ aparece com o nome dela, não como “degrau”", () => {
        const saida = html(
            <DescontoDoOrcamento
                erro={null}
                onAplicar={() => {}}
                doNivel={doNivel({ fonte: "vip", fonteRotulo: "Cliente+", percentual: 15, percentualEfetivo: 15 })}
                onAplicarDoNivel={() => {}}
                limite={totais()}
            />,
        );

        expect(saida).toContain("Cliente+");
        expect(saida).toContain("15 %");
    });

    it("limite vindo do nível de quem aplica mostra os dois números", () => {
        const saida = html(
            <DescontoDoOrcamento
                erro={null}
                onAplicar={() => {}}
                doNivel={null}
                limite={totais({ limiteDescontoPercent: 15, limiteDescontoDoNivel: 15, limiteDescontoFonte: "nivel" })}
            />,
        );

        expect(saida).toContain("15 % pelo seu nível");
        expect(saida).toContain("o da oficina é 10 %");
    });
});
