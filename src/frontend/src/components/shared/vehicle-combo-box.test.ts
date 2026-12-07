// Filtro de marcas da cascata FIPE (/os/nova, passo 1; /veiculos/novo).
//
// A grade de marcas tem ~90 cartões, e o campo de busca acima dela é o que faz a escolha caber num
// toque. O filtro é client-side, então o erro possível é de normalização: quem digita "citroen" e
// não acha "Citroën" conclui que a marca não está na lista e vai digitar marca/modelo à mão.
import { describe, expect, it } from "vitest";
import type { ItemFipe } from "@/lib/api/veiculos";
import { filtrarMarcas, filtrarModelos, rotuloDoAno } from "./vehicle-combo-box";

const marcas: ItemFipe[] = [
    { id: "1", label: "Honda" },
    { id: "2", label: "Citroën" },
    { id: "3", label: "VW - VolksWagen" },
    { id: "4", label: "Chevrolet" },
    { id: "5", label: "Hyundai" },
];

describe("filtrarMarcas", () => {
    it("sem texto devolve a lista inteira", () => {
        expect(filtrarMarcas(marcas, "")).toHaveLength(5);
        expect(filtrarMarcas(marcas, "   ")).toHaveLength(5);
    });

    it("acha por pedaço do nome, sem caixa", () => {
        expect(filtrarMarcas(marcas, "hon").map((m) => m.label)).toEqual(["Honda"]);
        expect(filtrarMarcas(marcas, "VOLKS").map((m) => m.label)).toEqual(["VW - VolksWagen"]);
        expect(filtrarMarcas(marcas, "vw").map((m) => m.label)).toEqual(["VW - VolksWagen"]);
    });

    it("ignora acento nos dois lados", () => {
        expect(filtrarMarcas(marcas, "citroen").map((m) => m.label)).toEqual(["Citroën"]);
        expect(filtrarMarcas(marcas, "citroën").map((m) => m.label)).toEqual(["Citroën"]);
    });

    it("casa no meio do nome, e não só no começo", () => {
        // De propósito: quem digita "wagen" quer a Volks, e quem digita "vw" também.
        expect(filtrarMarcas(marcas, "wagen").map((m) => m.label)).toEqual(["VW - VolksWagen"]);
        // "h" aparece em Honda, Chevrolet e Hyundai — com mais de um resultado o Enter não escolhe sozinho.
        expect(filtrarMarcas(marcas, "h")).toHaveLength(3);
    });

    it("sem resultado devolve vazio em vez de a lista toda", () => {
        expect(filtrarMarcas(marcas, "ferrari")).toEqual([]);
    });
});

// ── Modelos: um campo só, com busca flexível (pedido do dono em 07/12/2026) ───────────────────
//
// Os nomes da FIPE são hostis a quem digita: "Civic Sedan LXS 1.8/1.8 Flex 16V Aut. 4p",
// "GOL 1.6 MI TOTAL FLEX 8V 4P". Ninguém decora isso, então a busca tem de perdoar ordem de
// palavra, pontuação e acento — e ORDENAR, porque achar 12 e deixar o certo em nono é quase não
// achar.

const modelos: ItemFipe[] = [
    { id: "1", label: "Civic Sedan LXS 1.8/1.8 Flex 16V Aut. 4p", familia: "Civic" },
    { id: "2", label: "Civic Sedan EXL 2.0 Flex 16V Aut. 4p", familia: "Civic" },
    { id: "3", label: "Civic Coupe EX 1.6 16V", familia: "Civic" },
    { id: "4", label: "Fit LX 1.4/ 1.4 Flex 8V/16V", familia: "Fit" },
    { id: "5", label: "CR-V EX 2.0 16V 4WD Aut.", familia: "CR-V" },
];

describe("filtrarModelos", () => {
    /** Ids em ordem alfabética: para quando o teste fala de CONJUNTO, não de ranking. */
    const conjunto = (itens: ItemFipe[]) => itens.map((m) => m.id).sort();

    it("ordem das palavras não importa", () => {
        // Ninguém digita o nome da FIPE na ordem da FIPE.
        expect(conjunto(filtrarModelos(modelos, "civic sedan"))).toEqual(["1", "2"]);
        expect(conjunto(filtrarModelos(modelos, "sedan civic"))).toEqual(conjunto(filtrarModelos(modelos, "civic sedan")));
    });

    it("pontuação não importa nos dois lados", () => {
        // "1.8" tem de achar "1.8/1.8", e "18" também.
        expect(conjunto(filtrarModelos(modelos, "1.8"))).toEqual(["1"]);
        expect(conjunto(filtrarModelos(modelos, "18"))).toEqual(["1"]);
        // "16v" achando "16V" e "8V/16V" — todos têm.
        expect(conjunto(filtrarModelos(modelos, "16v"))).toEqual(["1", "2", "3", "4", "5"]);
        // "cr v" achando "CR-V".
        expect(conjunto(filtrarModelos(modelos, "cr v"))).toEqual(["5"]);
    });
    it("todas as palavras precisam bater — é um E, não um OU", () => {
        // "civic exl" não pode trazer os outros Civic.
        expect(filtrarModelos(modelos, "civic exl").map((m) => m.id)).toEqual(["2"]);
        expect(filtrarModelos(modelos, "civic ferrari")).toEqual([]);
    });

    it("acha pela família, não só pelo nome completo", () => {
        expect(filtrarModelos(modelos, "crv").map((m) => m.id)).toEqual(["5"]);
    });

    it("ordena por relevância: começo do nome primeiro, e o mais curto antes", () => {
        const ordem = filtrarModelos(
            [
                { id: "longo", label: "Gol Cross 1.6 T. Flex 16V 5p", familia: "Gol" },
                { id: "outro", label: "Voyage 1.6 Total Flex", familia: "Voyage" },
                { id: "curto", label: "Gol 1.0", familia: "Gol" },
            ],
            "gol",
        ).map((m) => m.id);

        // "Gol 1.0" antes de "Gol Cross"; "Voyage" não entra (não tem "gol").
        expect(ordem).toEqual(["curto", "longo"]);
    });

    it("sem texto devolve a lista como veio", () => {
        expect(filtrarModelos(modelos, "").map((m) => m.id)).toEqual(["1", "2", "3", "4", "5"]);
    });
});

// ── Rótulo do ano ─────────────────────────────────────────────────────────────────────────────
//
// Reclamação do dono: escolheu "Civic Sedan LXS 1.8/1.8 Flex 16V Aut. 4p" e a lista de anos só
// oferecia "2008 Gasolina". A FIPE devolve o combustível como CÓDIGO e trata flex como gasolina;
// o nome do modelo, que é texto dela mesma, diz "Flex". Com os dois na tela o sistema parece errado.

describe("rotuloDoAno", () => {
    it("carro flex deixa de aparecer como gasolina", () => {
        expect(rotuloDoAno("2008 Gasolina", "Civic Sedan LXS 1.8/1.8 Flex 16V Aut. 4p")).toBe("2008 Flex");
    });

    it("respeita diesel, elétrico, híbrido e álcool pelo nome do modelo", () => {
        expect(rotuloDoAno("2020 Diesel", "Hilux CD SRX 2.8 Diesel 4x4 Aut.")).toBe("2020 Diesel");
        expect(rotuloDoAno("2023 Gasolina", "Kwid E-Tech Elétrico")).toBe("2023 Elétrico");
        expect(rotuloDoAno("2022 Gasolina", "Corolla XEI 1.8 Hibrido Aut.")).toBe("2022 Híbrido");
        expect(rotuloDoAno("2006 Álcool", "Fiesta 1.0 Flex")).toBe("2006 Flex");
    });

    it("sem pista no nome do modelo, mantém o que a FIPE mandou", () => {
        expect(rotuloDoAno("2008 Gasolina", "Civic Sedan LX 1.7 16V")).toBe("2008 Gasolina");
        expect(rotuloDoAno("2008 Gasolina", null)).toBe("2008 Gasolina");
        expect(rotuloDoAno("32000 Zero km", "Onix Plus 1.0 Flex")).toBe("32000 Flex");
    });
});
