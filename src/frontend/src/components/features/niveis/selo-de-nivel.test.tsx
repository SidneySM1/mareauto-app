// Os dois selos — o contrato que os OUTROS módulos vão consumir (clientes, OS, Radar, busca).
//
// O que este arquivo trava, e não é estética:
//
//  1. **Os dois selos são visualmente DIFERENTES.** O do degrau é pílula redonda com pontinho; o da
//     marca é selo de canto reto com estrela. Se alguém trocar isso por "dois badges iguais de cor
//     diferente", a tela volta a ensinar que Cliente+ é o último degrau da escada — que é
//     exatamente o que NIVEIS §2 decidiu que ele NÃO é. A diferença não pode ser só a cor: numa
//     lista o olho compara cor primeiro, e quem não distingue cor não compara nada.
//  2. **Sem degrau e sem marca, não renderiza NADA** (nem `<span>` vazio, que viraria um buraco no
//     flex de toda linha de lista). Quem usa não precisa de `{cliente.degrau && <Selo/>}`, e com o
//     módulo desligado o DTO simplesmente não traz os campos.
//  3. **Cor que não é da paleta não quebra**: hex vai para `style` (mesmo caminho da cor de
//     calendário do mecânico, que também é dado), nome em inglês cai na cor equivalente.
//
// Render de servidor (`renderToStaticMarkup`): a suíte não tem DOM nesta base.
import { renderToStaticMarkup } from "react-dom/server";
import { describe, expect, it } from "vitest";
import { SeloDeNivel, SeloVip, SelosDoCliente } from "@/components/features/niveis/selo-de-nivel";

const OURO = { id: "d3", nome: "Cliente Ouro", cor: "ambar", ordem: 3 };

describe("SeloDeNivel · o selo do degrau", () => {
    it("mostra o nome do degrau e a ordem no título", () => {
        const html = renderToStaticMarkup(<SeloDeNivel degrau={OURO} />);
        expect(html).toContain("Cliente Ouro");
        expect(html).toContain('title="Nível 3: Cliente Ouro"');
    });

    it("é uma PÍLULA REDONDA com pontinho — a forma que o separa da marca", () => {
        const html = renderToStaticMarkup(<SeloDeNivel degrau={OURO} />);
        expect(html).toContain("rounded-full");
        // O pontinho da cor escolhida.
        expect(html).toContain("size-1.5");
    });

    it("sem degrau não renderiza nada", () => {
        expect(renderToStaticMarkup(<SeloDeNivel degrau={null} />)).toBe("");
        expect(renderToStaticMarkup(<SeloDeNivel degrau={undefined} />)).toBe("");
        // Nome vazio é o caso do DTO que trouxe o objeto mas não o nome.
        expect(renderToStaticMarkup(<SeloDeNivel degrau={{ nome: "" }} />)).toBe("");
    });

    it("cor da paleta vira token semântico, e não cor na mão", () => {
        const html = renderToStaticMarkup(<SeloDeNivel degrau={{ nome: "Prata", cor: "cinza-azulado" }} />);
        expect(html).toContain("utility-slate");
        expect(html).not.toContain("style=");
    });

    it("nome de cor em inglês (o que o backend pode ter semeado) cai na cor equivalente", () => {
        expect(renderToStaticMarkup(<SeloDeNivel degrau={{ nome: "Ouro", cor: "amber" }} />)).toContain("utility-yellow");
        expect(renderToStaticMarkup(<SeloDeNivel degrau={{ nome: "Base", cor: "neutral" }} />)).toContain("utility-neutral");
    });

    it("cor crua (hex) vai para o style do pontinho, sem quebrar o selo", () => {
        const html = renderToStaticMarkup(<SeloDeNivel degrau={{ nome: "Especial", cor: "#0e7490" }} />);
        expect(html).toContain("Especial");
        expect(html).toContain("background-color:#0e7490");
    });

    it("`soCor` rende só o pontinho, com o nome acessível", () => {
        const html = renderToStaticMarkup(<SeloDeNivel degrau={OURO} soCor />);
        expect(html).toContain('aria-label="Nível 3: Cliente Ouro"');
        expect(html).not.toContain(">Cliente Ouro<");
    });
});

describe("SeloVip · a marca Cliente+", () => {
    it("usa o nome que a oficina escolheu, e “Cliente+” quando não há nome", () => {
        expect(renderToStaticMarkup(<SeloVip vip nome="Parceiro" />)).toContain("Parceiro");
        expect(renderToStaticMarkup(<SeloVip vip />)).toContain("Cliente+");
        expect(renderToStaticMarkup(<SeloVip vip nome="   " />)).toContain("Cliente+");
    });

    it("é CANTO RETO e com ESTRELA — outra coisa, não um degrau acima", () => {
        const html = renderToStaticMarkup(<SeloVip vip />);
        expect(html).toContain("rounded-md");
        expect(html).not.toContain("rounded-full");
        // A estrela entra como <svg> do ícone.
        expect(html).toContain("<svg");
        expect(html).toContain("font-semibold");
    });

    it("sem marca não renderiza nada", () => {
        expect(renderToStaticMarkup(<SeloVip vip={false} />)).toBe("");
        expect(renderToStaticMarkup(<SeloVip vip={null} />)).toBe("");
        expect(renderToStaticMarkup(<SeloVip vip={undefined} />)).toBe("");
    });

    it("sem cor escolhida usa a cor da marca da oficina", () => {
        expect(renderToStaticMarkup(<SeloVip vip />)).toContain("utility-brand");
    });
});

describe("SelosDoCliente · os dois lado a lado", () => {
    it("degrau primeiro, marca depois", () => {
        const html = renderToStaticMarkup(<SelosDoCliente selo={{ degrau: OURO, vip: true }} nomeVip="Cliente+" />);
        expect(html.indexOf("Cliente Ouro")).toBeLessThan(html.indexOf("Cliente+"));
    });

    it("as duas marcas CONVIVEM: base + Cliente+ é combinação válida", () => {
        const html = renderToStaticMarkup(<SelosDoCliente selo={{ degrau: { id: "d1", nome: "Cliente", cor: "cinza", ordem: 1 }, vip: true }} />);
        expect(html).toContain("Cliente");
        expect(html).toContain("Cliente+");
    });

    it("degrau alto SEM a marca também é válido", () => {
        const html = renderToStaticMarkup(<SelosDoCliente selo={{ degrau: OURO, vip: false }} />);
        expect(html).toContain("Cliente Ouro");
        expect(html).not.toContain("Cliente+");
    });

    it("sem nada não renderiza nada — nem o span que viraria buraco na linha da lista", () => {
        expect(renderToStaticMarkup(<SelosDoCliente selo={{ degrau: null, vip: false }} />)).toBe("");
        expect(renderToStaticMarkup(<SelosDoCliente selo={null} />)).toBe("");
        expect(renderToStaticMarkup(<SelosDoCliente selo={undefined} />)).toBe("");
    });

    it("aceita o selo exatamente como o DTO de outro módulo o entrega (NIV-09)", () => {
        // `{degrau:{nome,cor,ordem}, vip:bool}` embutido, sem `id` — é o que a lista de OS manda.
        const doDtoDaOs = { degrau: { nome: "Cliente Prata", cor: "cinza-azulado", ordem: 2 }, vip: true };
        const html = renderToStaticMarkup(<SelosDoCliente selo={doDtoDaOs} nomeVip="VIP" corVip="roxo" />);
        expect(html).toContain("Cliente Prata");
        expect(html).toContain("VIP");
        expect(html).toContain("utility-purple");
    });
});
