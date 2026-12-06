// As URLs de imagem do módulo `veiculos` são a regra mais fácil de quebrar sem perceber: basta alguém
// montar a URL da Wikimedia ou do SimpleIcons direto e o front passa a depender de CDN de terceiro
// (proibido em CONTEXTO §4.6). Este teste tranca isso.
import { describe, expect, it } from "vitest";
import { brandLogoUrl, previewImageUrl, veiculosKeys } from "./veiculos";

describe("previewImageUrl", () => {
    it("aponta para a rota anônima do próprio backend", () => {
        const url = previewImageUrl("Honda", "Civic", 2008);

        expect(url).toBe("/api/vehicles/preview/imagem?brand=Honda&model=Civic&year=2008");
    });

    it("escapa marca e modelo com espaço e acento", () => {
        const url = previewImageUrl("Mercedes-Benz", "C 180", 2020)!;

        expect(url).toContain("brand=Mercedes-Benz");
        expect(url).toContain("model=C+180");
        expect(url.startsWith("/api/vehicles/")).toBe(true);
    });

    it("não vaza CDN de terceiro", () => {
        const url = previewImageUrl("Honda", "Civic", 2008)!;

        expect(url).not.toContain("wikimedia");
        expect(url).not.toContain("http");
    });

    it("sem ano, omite o parâmetro", () => {
        expect(previewImageUrl("Fiat", "Argo")).toBe("/api/vehicles/preview/imagem?brand=Fiat&model=Argo");
    });

    it("sem marca ou modelo devolve null (a tela usa a silhueta)", () => {
        expect(previewImageUrl(null, "Civic", 2008)).toBeNull();
        expect(previewImageUrl("Honda", "   ", 2008)).toBeNull();
        expect(previewImageUrl(undefined, undefined)).toBeNull();
    });
});

describe("brandLogoUrl", () => {
    it("usa a rota do backend, que nunca devolve 404", () => {
        expect(brandLogoUrl("Honda")).toBe("/api/vehicles/brands/Honda/logo");
    });

    it("escapa o nome da marca da FIPE", () => {
        expect(brandLogoUrl("VW - VolksWagen")).toBe("/api/vehicles/brands/VW%20-%20VolksWagen/logo");
    });

    it("sem marca devolve null", () => {
        expect(brandLogoUrl("")).toBeNull();
        expect(brandLogoUrl(null)).toBeNull();
    });
});

describe("veiculosKeys", () => {
    it("toda chave começa por veiculos + tenant (PLANO §5)", () => {
        const chaves = [
            veiculosKeys.lista("t1", {}),
            veiculosKeys.ficha("t1", "v1"),
            veiculosKeys.km("t1", "v1"),
            veiculosKeys.porPlaca("t1", "ABC1D23"),
            veiculosKeys.lookup("t1", "ABC1D23"),
            veiculosKeys.marcas("t1", "Car"),
            veiculosKeys.modelos("t1", "Car", "25", ""),
            veiculosKeys.anos("t1", "Car", "25", "5149"),
            veiculosKeys.veiculoFipe("t1", "Car", "25", "5149", "2008-3"),
            veiculosKeys.clientes("t1", "maria"),
        ];

        for (const chave of chaves) {
            expect(chave[0]).toBe("veiculos");
            expect(chave[1]).toBe("t1");
        }
    });
});
