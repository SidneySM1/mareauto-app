// O editor de regra, que é a peça mais arriscada da tela: ele monta campos a partir de um CATÁLOGO
// que vem do servidor, e cada tipo de métrica rende um campo diferente. Um tipo novo, um `Select`
// com `value` fora das `options`, um `valor` que veio como objeto — qualquer um derruba a tela
// inteira sem erro de compilação.
//
// Também trava a decisão que o front não pode desfazer: **a lista de métricas não está escrita no
// front**. O editor desenha o que `metricas` trouxer; sem catálogo, ele explica em vez de abrir um
// `Select` vazio.
//
// Render de servidor (`renderToStaticMarkup`): a suíte não tem DOM nesta base.
import { renderToStaticMarkup } from "react-dom/server";
import { describe, expect, it, vi } from "vitest";
import { BeneficiosEfetivos } from "@/components/features/niveis/beneficios-efetivos";
import { EditorDeBeneficios, EditorDeEfeitos } from "@/components/features/niveis/editor-de-beneficios";
import { EditorDeRegra } from "@/components/features/niveis/editor-de-regra";
import { ResultadoDaSimulacao } from "@/components/features/niveis/simulacao";
import { ApiError } from "@/lib/api/client";
import { BENEFICIOS_VAZIOS, EFEITOS_VAZIOS, type MetricaDeNivel, type NoDeRegra, REGRA_MAX_CONDICOES } from "@/lib/api/niveis";

vi.mock("@/lib/notify", () => ({ notify: { success: () => {}, warning: () => {}, error: () => {} } }));

const METRICAS: MetricaDeNivel[] = [
    { campo: "servicos12m", rotulo: "Serviços em 12 meses", tipo: "numero", unidade: null, alvo: null, faixa: null },
    { campo: "valorGasto12m", rotulo: "Valor gasto em 12 meses", tipo: "dinheiro", unidade: "R$", alvo: null, faixa: null },
    { campo: "aderenciaPreventiva", rotulo: "Aderência ao plano preventivo", tipo: "percentual", unidade: "%", alvo: null, faixa: null },
    { campo: "inadimplente", rotulo: "Inadimplente", tipo: "booleano", unidade: null, alvo: null, faixa: null },
    { campo: "cidade", rotulo: "Cidade", tipo: "texto", unidade: null, alvo: null, faixa: null },
    { campo: "primeiraOrdem", rotulo: "Primeira ordem", tipo: "data", unidade: null, alvo: null, faixa: null },
];

function render(regra: NoDeRegra | null, metricas = METRICAS) {
    return renderToStaticMarkup(<EditorDeRegra regra={regra} metricas={metricas} contexto="Cliente Ouro" onChange={() => {}} />);
}

describe("EditorDeRegra", () => {
    it("sem catálogo de métricas, EXPLICA em vez de abrir um Select vazio", () => {
        const html = render(null, []);
        expect(html).toContain("catálogo de métricas não veio");
        expect(html).not.toContain("Acrescentar condição");
    });

    it("sem regra, diz que ninguém entra pelo cálculo (e não que entra todo mundo)", () => {
        const html = render(null);
        expect(html).toContain("Sem condição");
        expect(html).toContain("sem regra");
        expect(html).toContain("Acrescentar condição");
    });

    it("monta o Select de métrica a partir do catálogo recebido, com TODOS os rótulos", () => {
        const html = render({ modo: "e", condicoes: [{ campo: "servicos12m", op: ">=", valor: 3 }] });
        for (const metrica of METRICAS) expect(html).toContain(metrica.rotulo);
    });

    it("o operador é mostrado em português, não em símbolo, no campo que se escolhe", () => {
        const html = render({ modo: "e", condicoes: [{ campo: "servicos12m", op: ">=", valor: 3 }] });
        expect(html).toContain("pelo menos");
        // No RESUMO o símbolo volta, porque lá o espaço é curto.
        expect(html).toContain("Serviços em 12 meses ≥ 3");
    });

    it("booleano só oferece igualdade, e o valor é Sim/Não (não true/false)", () => {
        const html = render({ modo: "e", condicoes: [{ campo: "inadimplente", op: "=", valor: false }] });
        expect(html).toContain("Sim");
        expect(html).toContain("Não");
        expect(html).toContain("igual a");
        expect(html).toContain("diferente de");
        // "pelo menos verdadeiro" não quer dizer nada: operador de ordem não é oferecido.
        expect(html).not.toContain("pelo menos");
        // No resumo, booleano vira frase: "não inadimplente".
        expect(html).toContain("não inadimplente");
    });

    it("cada TIPO de métrica rende o campo certo, e nenhum deles lança", () => {
        const dinheiro = render({ modo: "e", condicoes: [{ campo: "valorGasto12m", op: ">=", valor: 2000 }] });
        expect(dinheiro).toContain("R$");

        const percentual = render({ modo: "e", condicoes: [{ campo: "aderenciaPreventiva", op: ">=", valor: 70 }] });
        expect(percentual).toContain("%");

        const texto = render({ modo: "e", condicoes: [{ campo: "cidade", op: "contem", valor: "Fortaleza" }] });
        expect(texto).toContain("contém");
        expect(texto).toContain("Fortaleza");

        const data = render({ modo: "e", condicoes: [{ campo: "primeiraOrdem", op: ">=", valor: "2026-01-01" }] });
        expect(data).toContain('type="date"');
    });

    it("grupo aninhado (o caso do degrau Ouro: A e (B ou C)) renderiza com o próprio combinador", () => {
        const html = render({
            modo: "e",
            condicoes: [
                { campo: "servicos12m", op: ">=", valor: 6 },
                {
                    modo: "ou",
                    condicoes: [
                        { campo: "aderenciaPreventiva", op: ">=", valor: 70 },
                        { campo: "valorGasto12m", op: ">=", valor: 5000 },
                    ],
                },
            ],
        });

        expect(html).toContain("Remover grupo");
        expect(html).toContain("Acrescentar condição ao grupo");
        expect(html).toContain("Qualquer uma das condições");
        // O resumo mostra o parêntese, que é o que deixa a precedência visível.
        expect(html).toContain("(Aderência ao plano preventivo ≥ 70 ou Valor gasto em 12 meses ≥ 5.000)");
    });

    it("condição de métrica que saiu do catálogo não é apagada em silêncio — é marcada", () => {
        // É o que acontece quando a oficina desliga o módulo financeiro: `valorGasto12m` sai do
        // catálogo. Apagar a regra de alguém sem avisar é o pior resultado possível.
        const semFinanceiro = METRICAS.filter((m) => m.campo !== "valorGasto12m");
        const html = render({ modo: "e", condicoes: [{ campo: "valorGasto12m", op: ">=", valor: 2000 }] }, semFinanceiro);

        expect(html).toContain("Fora do catálogo");
        expect(html).toContain("valorGasto12m");
    });

    it("no limite de condições do avaliador, avisa e desabilita o acréscimo", () => {
        const condicoes = Array.from({ length: REGRA_MAX_CONDICOES }, () => ({ campo: "servicos12m", op: ">=" as const, valor: 1 }));
        const html = render({ modo: "e", condicoes });
        expect(html).toContain(`Limite de ${REGRA_MAX_CONDICOES} condições`);
        expect(html).toContain("disabled");
    });

    it("condição solta (sem grupo) vinda do servidor é aceita", () => {
        const html = render({ campo: "servicos12m", op: ">=", valor: 3 });
        expect(html).toContain("Serviços em 12 meses");
        // Com uma condição só, o combinador "e/ou" não aparece — não há o que combinar.
        expect(html).not.toContain("Todas as condições");
    });
});

describe("EditorDeBeneficios e EditorDeEfeitos", () => {
    it("todo benefício aparece com a linha que diz ONDE ele age", () => {
        const html = renderToStaticMarkup(
            <EditorDeBeneficios beneficios={{ ...BENEFICIOS_VAZIOS, descontoPercentual: 10, cortesias: ["Café"] }} contexto="Ouro" onChange={() => {}} />,
        );

        expect(html).toContain("Desconto automático");
        expect(html).toContain("o maior vence");
        expect(html).toContain("Prioridade na agenda");
        expect(html).toContain("Garantia estendida (dias)");
        expect(html).toContain("Garantia estendida (km)");
        expect(html).toContain("Cortesias");
        expect(html).toContain("Café");
        expect(html).toContain("Peso no Radar");
        expect(html).toContain("Avisar o cliente");
        expect(html).toContain("aceitou receber mensagens de relacionamento");
    });

    it("sem cortesia alguma, diz o que isso significa no check-in", () => {
        const html = renderToStaticMarkup(<EditorDeBeneficios beneficios={BENEFICIOS_VAZIOS} contexto="Prata" onChange={() => {}} />);
        expect(html).toContain("Nenhuma cortesia");
    });

    it("os efeitos da equipe avisam o que depende do módulo financeiro", () => {
        const comFinanceiro = renderToStaticMarkup(<EditorDeEfeitos efeitos={EFEITOS_VAZIOS} financeiroLigado onChange={() => {}} />);
        expect(comFinanceiro).toContain("Comissão do nível");
        expect(comFinanceiro).not.toContain("Precisa do módulo Financeiro");

        const semFinanceiro = renderToStaticMarkup(<EditorDeEfeitos efeitos={EFEITOS_VAZIOS} financeiroLigado={false} onChange={() => {}} />);
        expect(semFinanceiro).toContain("Precisa do módulo Financeiro ligado");
        expect(semFinanceiro).toContain("Marca “Pronto” sem conferência");
        expect(semFinanceiro).toContain("Pode dar desconto até");
    });
});

describe("BeneficiosEfetivos · a fonte de cada benefício", () => {
    it("mostra valor formatado e de onde veio, com o nome que a oficina deu à marca", () => {
        const html = renderToStaticMarkup(
            <BeneficiosEfetivos
                nomeVip="Parceiro"
                beneficios={[
                    { chave: "descontoPercentual", rotulo: "Desconto automático", valor: 15, fonte: "vip" },
                    { chave: "garantiaDias", rotulo: "Garantia estendida (dias)", valor: 30, fonte: "degrau" },
                    { chave: "cortesias", rotulo: "Cortesias", valor: ["Café", "Leva-e-traz"], fonte: "degrau" },
                    { chave: "avisarSubida", rotulo: "Avisar o cliente", valor: true, fonte: "degrau" },
                ]}
            />,
        );

        expect(html).toContain("15%");
        expect(html).toContain("30 dias");
        expect(html).toContain("Café, Leva-e-traz");
        expect(html).toContain("Sim");
        expect(html).toContain("Parceiro");
        expect(html).toContain("Degrau");
    });

    it("sem benefício, explica em vez de mostrar lista vazia", () => {
        const html = renderToStaticMarkup(<BeneficiosEfetivos beneficios={[]} />);
        expect(html).toContain("Nenhum benefício ligado");
    });
});

describe("ResultadoDaSimulacao", () => {
    it("antes de simular, convida a simular e diz que nada é gravado", () => {
        const html = renderToStaticMarkup(<ResultadoDaSimulacao simulacao={null} />);
        expect(html).toContain("Nada é gravado");
    });

    it("mostra quantos caem em cada degrau, de onde vêm, e o efeito na marca", () => {
        const html = renderToStaticMarkup(
            <ResultadoDaSimulacao
                nomeVip="Cliente+"
                totalDeClientes={158}
                simulacao={{
                    degraus: [
                        { nome: "Cliente", ordem: 1, clientes: 120, de: [] },
                        { nome: "Cliente Prata", ordem: 2, clientes: 30, de: [{ degrau: "Cliente", quantos: 12 }] },
                        { nome: "Cliente Ouro", ordem: 3, clientes: 8, de: [{ degrau: "Cliente Prata", quantos: 3 }] },
                    ],
                    vip: { quantos: 4, ganham: 1, perdem: 2 },
                }}
            />,
        );

        expect(html).toContain("nada foi salvo");
        expect(html).toContain("158 clientes classificados");
        expect(html).toContain("12 de Cliente");
        expect(html).toContain("Cliente Ouro");
        expect(html).toContain("clientes ficariam com a marca");
        // Quem foi marcado na mão não perde a marca — a tela avisa quando há perda prevista.
        expect(html).toContain("marca posta na mão nenhum cálculo tira");
    });

    it("erro de simulação aparece como aviso, e módulo desligado tem texto próprio", () => {
        const desligado = renderToStaticMarkup(<ResultadoDaSimulacao simulacao={null} erro={new ApiError(409, "x", { code: "niveis_desligado" })} />);
        expect(desligado).toContain("módulo de níveis está desligado");

        const outro = renderToStaticMarkup(<ResultadoDaSimulacao simulacao={null} erro={new ApiError(400, "A regra passou de 24 condições.")} />);
        expect(outro).toContain("A regra passou de 24 condições.");
    });
});
