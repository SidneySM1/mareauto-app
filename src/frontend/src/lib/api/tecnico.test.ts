// A camada de API da biblioteca técnica tem quatro coisas fáceis de quebrar sem ninguém perceber:
//
//   · `tipo` vai como lista separada por VÍRGULA (é o que `TiposDeLink.Lista` faz parse no backend).
//     Mandar `tipo=a&tipo=b` faria o back ler só o primeiro e a tela mostrar o acervo errado, sem
//     erro nenhum;
//   · `incluirInativos` só é enviado quando é `true` — um `incluirInativos=false` na query faria o
//     back receber a string "false", que não é o que ele compara;
//   · `usei` é `POST` sem corpo, e é a chamada que ordena o acervo. Se ela virar `GET` (ou cair num
//     caminho errado), a contagem para de subir e a ordem "mais usados primeiro" congela em silêncio;
//   · NÃO EXISTE upload aqui. O conteúdo é licenciado e a cópia põe a oficina em risco de direito
//     autoral (APIS-EXTERNAS-VERIFICADAS §8); o último teste trava a ausência da função, porque é
//     mais fácil alguém acrescentar um `enviarArquivo` do que ler a §8.
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { tecnicoApi, tecnicoKeys } from "./tecnico";

interface Chamada {
    url: string;
    init: RequestInit | undefined;
}

let chamadas: Chamada[];

beforeEach(() => {
    chamadas = [];
    vi.stubGlobal("fetch", (url: string, init?: RequestInit) => {
        chamadas.push({ url: String(url), init });
        return Promise.resolve(
            new Response(JSON.stringify({ items: [], total: 0, page: 1, pageSize: 20, buscas: [], sistemas: [] }), {
                status: 200,
                headers: { "Content-Type": "application/json" },
            }),
        );
    });
});

afterEach(() => vi.unstubAllGlobals());

/** `Array.at` não está no `lib` do tsconfig; índice puro resolve igual. */
const ultima = () => chamadas[chamadas.length - 1];

const corpo = () => JSON.parse(String(ultima().init?.body));

describe("tecnicoApi.buscas", () => {
    it("sem nada manda só o caminho, sem parâmetro vazio", async () => {
        await tecnicoApi.buscas();

        expect(ultima().url).toBe("/api/tecnico/buscas");
    });

    it("manda o veiculoId quando existe — é o servidor que resolve marca, família e ano", async () => {
        await tecnicoApi.buscas({ veiculoId: "v-1", sistema: "freios", buscador: "Google" });

        const url = ultima().url;
        expect(url).toContain("veiculoId=v-1");
        expect(url).toContain("sistema=freios");
        expect(url).toContain("buscador=Google");
    });

    it("aceita marca, família, modelo, ano e categoria soltos (veículo que ainda não existe)", async () => {
        await tecnicoApi.buscas({ marca: "Honda", familia: "CG 160", modelo: "CG 160 FAN", ano: 2018, categoria: "Motorcycle" });

        const url = ultima().url;
        expect(url).toContain("marca=Honda");
        expect(url).toContain("familia=CG+160");
        expect(url).toContain("ano=2018");
        expect(url).toContain("categoria=Motorcycle");
        expect(url).not.toContain("veiculoId");
    });
});

describe("tecnicoApi.listar", () => {
    it("junta os tipos com vírgula, nunca a chave repetida", async () => {
        await tecnicoApi.listar({ tipo: ["diagrama", "manual"] });

        const url = ultima().url;
        expect(url).toContain("tipo=diagrama%2Cmanual");
        expect(url.match(/tipo=/g)).toHaveLength(1);
    });

    it("só manda incluirInativos quando é true", async () => {
        await tecnicoApi.listar({ incluirInativos: false });
        expect(ultima().url).not.toContain("incluirInativos");

        await tecnicoApi.listar({ incluirInativos: true });
        expect(ultima().url).toContain("incluirInativos=true");
    });

    it("passa o recorte do veículo, a busca e a paginação", async () => {
        await tecnicoApi.listar({ veiculoId: "v-1", sistema: "elétrica", q: "painel", page: 2, pageSize: 50 });

        const url = ultima().url;
        expect(url).toContain("veiculoId=v-1");
        expect(url).toContain("sistema=el%C3%A9trica");
        expect(url).toContain("q=painel");
        expect(url).toContain("page=2");
        expect(url).toContain("pageSize=50");
    });

    it("tipo vazio não vira parâmetro", async () => {
        await tecnicoApi.listar({ tipo: [] });

        expect(ultima().url).toBe("/api/tecnico/links");
    });
});

describe("tecnicoApi escritas", () => {
    it("criar é POST com o corpo inteiro", async () => {
        await tecnicoApi.criar({
            titulo: "Diagrama do Gol",
            url: "https://exemplo.local/gol",
            tipo: "diagrama",
            marca: "Volkswagen",
            familia: "Gol",
            anoDe: 2008,
            anoAte: 2013,
            sistema: "elétrica",
        });

        expect(ultima().url).toBe("/api/tecnico/links");
        expect(ultima().init?.method).toBe("POST");
        expect(corpo()).toMatchObject({ titulo: "Diagrama do Gol", tipo: "diagrama", anoDe: 2008, anoAte: 2013 });
    });

    it("editar é PUT no id e aceita ativo para devolver ao acervo", async () => {
        await tecnicoApi.editar("l-1", { titulo: "t", url: "https://exemplo.local", tipo: "manual", ativo: true });

        expect(ultima().url).toBe("/api/tecnico/links/l-1");
        expect(ultima().init?.method).toBe("PUT");
        expect(corpo().ativo).toBe(true);
    });

    it("remover é DELETE (que INATIVA — o link pode estar citado numa OS antiga)", async () => {
        await tecnicoApi.remover("l-1");

        expect(ultima().url).toBe("/api/tecnico/links/l-1");
        expect(ultima().init?.method).toBe("DELETE");
    });

    it("usei é POST em /usei, sem corpo", async () => {
        await tecnicoApi.usei("l-1");

        expect(ultima().url).toBe("/api/tecnico/links/l-1/usei");
        expect(ultima().init?.method).toBe("POST");
        expect(ultima().init?.body).toBeUndefined();
    });

    it("não existe upload, download nem proxy de arquivo neste cliente", () => {
        // APIS-EXTERNAS-VERIFICADAS §8: manual, diagrama e vista explodida são conteúdo licenciado.
        // Hospedar cópia é violação de direito autoral, e o risco cai na oficina.
        const nomes = Object.keys(tecnicoApi);
        expect(nomes).toEqual(["buscas", "listar", "criar", "editar", "remover", "usei"]);
        for (const proibido of ["enviar", "upload", "baixar", "download", "arquivo", "pdf"]) {
            expect(nomes.some((n) => n.toLowerCase().includes(proibido))).toBe(false);
        }
    });
});

describe("tecnicoKeys", () => {
    it("começa sempre com o módulo e o tenant (CONTEXTO §5.2)", () => {
        expect(tecnicoKeys.todas("t-1")).toEqual(["tecnico", "t-1"]);
        expect(tecnicoKeys.links("t-1", { q: "x" })).toEqual(["tecnico", "t-1", "links", { q: "x" }]);
        expect(tecnicoKeys.buscas("t-1", { veiculoId: "v" })).toEqual(["tecnico", "t-1", "buscas", { veiculoId: "v" }]);
    });

    it("tenant indefinido vira null, para a chave não mudar de forma entre dois renders", () => {
        expect(tecnicoKeys.todas(undefined)).toEqual(["tecnico", null]);
    });
});
