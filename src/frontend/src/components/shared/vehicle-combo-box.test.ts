// Filtro de marcas da cascata FIPE (/os/nova, passo 1; /veiculos/novo).
//
// A grade de marcas tem ~90 cartões, e o campo de busca acima dela é o que faz a escolha caber num
// toque. O filtro é client-side, então o erro possível é de normalização: quem digita "citroen" e
// não acha "Citroën" conclui que a marca não está na lista e vai digitar marca/modelo à mão.
import { describe, expect, it } from "vitest";
import { filtrarMarcas } from "./vehicle-combo-box";
import type { ItemFipe } from "@/lib/api/veiculos";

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
