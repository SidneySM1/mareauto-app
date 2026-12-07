// localStorage LANÇA em janela anônima, com dados de site bloqueados e com a cota cheia. Este
// arquivo existe para garantir que a busca continua funcionando nos três casos — e que o histórico
// é por USUÁRIO (o mecânico não vê o que o dono procurou no mesmo computador do balcão).
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { BUSCA_MAX_RECENTES } from "@/lib/labels/busca";
import { chaveDeBuscasRecentes, guardarBuscaRecente, lerBuscasRecentes, limparBuscasRecentes } from "./buscas-recentes";

/** localStorage de mentira, com interruptor para simular storage bloqueado. */
function storageFake(options: { quebrado?: boolean } = {}) {
    const dados = new Map<string, string>();
    const estourar = () => {
        if (options.quebrado) throw new DOMException("bloqueado", "SecurityError");
    };
    return {
        dados,
        api: {
            getItem: (k: string) => {
                estourar();
                return dados.get(k) ?? null;
            },
            setItem: (k: string, v: string) => {
                estourar();
                dados.set(k, v);
            },
            removeItem: (k: string) => {
                estourar();
                dados.delete(k);
            },
        },
    };
}

let storage: ReturnType<typeof storageFake>;

beforeEach(() => {
    storage = storageFake();
    vi.stubGlobal("localStorage", storage.api);
});

afterEach(() => vi.unstubAllGlobals());

describe("chave por usuário", () => {
    it("usa a MESMA chave da paleta da fundação (uma lista só)", () => {
        expect(chaveDeBuscasRecentes("u-1")).toBe("mare_recent_searches:u-1");
    });

    it("sem usuário cai em `anon` em vez de vazar para a chave de outro", () => {
        expect(chaveDeBuscasRecentes(null)).toBe("mare_recent_searches:anon");
        expect(chaveDeBuscasRecentes(undefined)).toBe("mare_recent_searches:anon");
    });

    it("histórico de um usuário não aparece no do outro", () => {
        guardarBuscaRecente("u-1", "ABC1D23");
        expect(lerBuscasRecentes("u-1")).toEqual(["ABC1D23"]);
        expect(lerBuscasRecentes("u-2")).toEqual([]);
    });
});

describe("guardar e ler", () => {
    it("mais recente primeiro", () => {
        guardarBuscaRecente("u-1", "civic");
        guardarBuscaRecente("u-1", "ABC1D23");

        expect(lerBuscasRecentes("u-1")).toEqual(["ABC1D23", "civic"]);
    });

    it("não repete o mesmo termo (nem com caixa diferente): sobe para o topo", () => {
        guardarBuscaRecente("u-1", "Civic");
        guardarBuscaRecente("u-1", "gol");
        guardarBuscaRecente("u-1", "civic");

        expect(lerBuscasRecentes("u-1")).toEqual(["civic", "gol"]);
    });

    it("corta em cinco (TELAS §2)", () => {
        for (const termo of ["a1", "b2", "c3", "d4", "e5", "f6", "g7"]) guardarBuscaRecente("u-1", termo);

        const lista = lerBuscasRecentes("u-1");
        expect(lista).toHaveLength(BUSCA_MAX_RECENTES);
        expect(lista[0]).toBe("g7");
        expect(lista).not.toContain("a1");
    });

    it("ignora termo curto ou só espaço (a busca nem roda com menos de 2 chars)", () => {
        guardarBuscaRecente("u-1", "a");
        guardarBuscaRecente("u-1", "   ");
        guardarBuscaRecente("u-1", "");

        expect(lerBuscasRecentes("u-1")).toEqual([]);
    });

    it("tira os espaços das pontas antes de guardar", () => {
        guardarBuscaRecente("u-1", "  ABC1D23  ");

        expect(lerBuscasRecentes("u-1")).toEqual(["ABC1D23"]);
    });

    it("devolve a lista nova, para a tela não precisar reler", () => {
        expect(guardarBuscaRecente("u-1", "civic")).toEqual(["civic"]);
        expect(guardarBuscaRecente("u-1", "gol")).toEqual(["gol", "civic"]);
    });

    it("limpa o histórico do usuário", () => {
        guardarBuscaRecente("u-1", "civic");
        guardarBuscaRecente("u-2", "gol");

        limparBuscasRecentes("u-1");

        expect(lerBuscasRecentes("u-1")).toEqual([]);
        expect(lerBuscasRecentes("u-2")).toEqual(["gol"]);
    });
});

describe("conteúdo estranho não quebra a paleta", () => {
    it("JSON corrompido vira lista vazia", () => {
        storage.dados.set(chaveDeBuscasRecentes("u-1"), "{isso não é json");

        expect(lerBuscasRecentes("u-1")).toEqual([]);
    });

    it("JSON que não é lista vira lista vazia", () => {
        storage.dados.set(chaveDeBuscasRecentes("u-1"), JSON.stringify({ a: 1 }));

        expect(lerBuscasRecentes("u-1")).toEqual([]);
    });

    it("descarta itens que não são texto e os vazios", () => {
        storage.dados.set(chaveDeBuscasRecentes("u-1"), JSON.stringify(["civic", 42, null, "  ", "gol"]));

        expect(lerBuscasRecentes("u-1")).toEqual(["civic", "gol"]);
    });
});

describe("storage bloqueado (janela anônima, cookies de site desligados)", () => {
    beforeEach(() => {
        storage = storageFake({ quebrado: true });
        vi.stubGlobal("localStorage", storage.api);
    });

    it("ler não lança: devolve lista vazia", () => {
        expect(() => lerBuscasRecentes("u-1")).not.toThrow();
        expect(lerBuscasRecentes("u-1")).toEqual([]);
    });

    it("guardar não lança: a busca segue sem histórico", () => {
        expect(() => guardarBuscaRecente("u-1", "civic")).not.toThrow();
        expect(guardarBuscaRecente("u-1", "civic")).toEqual(["civic"]);
    });

    it("limpar não lança", () => {
        expect(() => limparBuscasRecentes("u-1")).not.toThrow();
    });
});

describe("sem localStorage nenhum (SSR, teste em node)", () => {
    beforeEach(() => {
        vi.stubGlobal("localStorage", undefined);
    });

    it("as três funções respondem sem lançar", () => {
        expect(lerBuscasRecentes("u-1")).toEqual([]);
        expect(guardarBuscaRecente("u-1", "civic")).toEqual(["civic"]);
        expect(() => limparBuscasRecentes("u-1")).not.toThrow();
    });
});
