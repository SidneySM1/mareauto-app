// Contrato do cliente de API (API §3). O `request` é trocado por um espião: o que se verifica é
// MÉTODO, CAMINHO e CORPO — o que o backend recebe —, não a resposta.
//
// A verificação que mais importa está no fim: `configuracoesKeys.tudo` tem de ser EXATAMENTE a
// `settingsQueryKey` da fundação. Se as duas divergirem, a tela salva, o servidor grava e o menu do
// app continua mostrando o estado antigo até alguém recarregar a página — sem erro em lugar nenhum.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { settingsQueryKey } from "@/lib/settings";

type ArgsDoRequest = [caminho: string, opcoes?: Record<string, unknown>];

const request = vi.fn<(...args: ArgsDoRequest) => Promise<unknown>>(() => Promise.resolve({}));

// A fábrica do `vi.mock` é içada acima dos imports: ela devolve uma seta que só olha `request` na
// HORA DA CHAMADA. Devolver `request` direto cairia na zona morta do `const`.
vi.mock("@/lib/api/client", async (importOriginal) => {
    const original = await importOriginal<typeof import("@/lib/api/client")>();
    return { ...original, request: (...args: ArgsDoRequest) => request(...args) };
});

const { configuracoesApi, configuracoesKeys } = await import("@/lib/api/configuracoes");

/** Último par (caminho, opções) que o cliente mandou ao `request`. */
function chamada() {
    const chamadas = request.mock.calls;
    const ultima = chamadas[chamadas.length - 1];
    return { caminho: ultima[0], opcoes: ultima[1] ?? {} };
}

beforeEach(() => request.mockClear());

describe("configuracoesApi", () => {
    it("GET /configuracoes sem query", async () => {
        await configuracoesApi.obter();
        expect(chamada().caminho).toBe("/configuracoes");
    });

    it("as cinco gravações da fundação usam PUT no caminho de API §3", async () => {
        const casos: [() => Promise<unknown>, string][] = [
            [() => configuracoesApi.salvarOficina({ nome: "Maré" }), "/configuracoes/oficina"],
            [() => configuracoesApi.salvarModulos({ estoque: true }), "/configuracoes/modulos"],
            [() => configuracoesApi.salvarParametros({ radarDailyLimit: 40 }), "/configuracoes/parametros"],
            [() => configuracoesApi.salvarTermos({ termoCheckIn: "x" }), "/configuracoes/termos"],
            [() => configuracoesApi.salvarChips({ chips: ["Freio"] }), "/configuracoes/chips-queixa"],
        ];

        for (const [chamar, caminho] of casos) {
            await chamar();
            const c = chamada();
            expect(c.caminho).toBe(caminho);
            expect(c.opcoes.method).toBe("PUT");
            expect(c.opcoes.body).toBeDefined();
        }
    });

    it("manda só o que recebeu, para nulo continuar significando \"não mexer\"", async () => {
        await configuracoesApi.salvarParametros({ radarDailyLimit: 40 });
        expect(chamada().opcoes.body).toEqual({ radarDailyLimit: 40 });
    });

    it("restaurar padrão de termos e de chips vai no mesmo PUT, com a bandeira", async () => {
        await configuracoesApi.salvarTermos({ restaurarPadrao: true });
        expect(chamada().opcoes.body).toEqual({ restaurarPadrao: true });

        await configuracoesApi.salvarChips({ restaurarPadrao: true });
        expect(chamada().opcoes.body).toEqual({ restaurarPadrao: true });
    });

    it("o logo sobe em /arquivos com o campo `file` e o escopo", async () => {
        const arquivo = new File(["x"], "logo.png", { type: "image/png" });
        await configuracoesApi.enviarLogo(arquivo);

        const c = chamada();
        expect(c.caminho).toBe("/arquivos");
        expect(c.opcoes.method).toBe("POST");
        const form = c.opcoes.body as FormData;
        expect(form).toBeInstanceOf(FormData);
        // O endpoint da fundação lê `form.Files.GetFile("file")` (API §23).
        expect(form.get("file")).toBeInstanceOf(File);
        expect(form.get("escopo")).toBe("logo");
    });

    it("baias: lista, cria, atualiza, remove e restaura", async () => {
        await configuracoesApi.baias.listar(true);
        expect(chamada()).toMatchObject({ caminho: "/configuracoes/baias", opcoes: { query: { ativas: true } } });

        await configuracoesApi.baias.criar({ nome: "Rampa 3", tipo: "Lift" });
        expect(chamada()).toMatchObject({ caminho: "/configuracoes/baias", opcoes: { method: "POST" } });

        await configuracoesApi.baias.atualizar("b1", { ativa: false });
        expect(chamada()).toMatchObject({ caminho: "/configuracoes/baias/b1", opcoes: { method: "PUT" } });

        await configuracoesApi.baias.remover("b1");
        expect(chamada()).toMatchObject({ caminho: "/configuracoes/baias/b1", opcoes: { method: "DELETE" } });

        await configuracoesApi.baias.restaurarPadrao();
        expect(chamada()).toMatchObject({ caminho: "/configuracoes/baias/restaurar-padrao", opcoes: { method: "POST" } });
    });

    it("horários: os dias vão aninhados em `dias`", async () => {
        await configuracoesApi.horarios.listar();
        expect(chamada().caminho).toBe("/configuracoes/horarios");

        await configuracoesApi.horarios.salvar([{ diaSemana: 6, fechado: true }]);
        const c = chamada();
        expect(c.caminho).toBe("/configuracoes/horarios");
        expect(c.opcoes.method).toBe("PUT");
        expect(c.opcoes.body).toEqual({ dias: [{ diaSemana: 6, fechado: true }] });
    });

    it("checklists: CRUD de modelo e restaurar padrão", async () => {
        await configuracoesApi.checklists.listar();
        expect(chamada().caminho).toBe("/configuracoes/checklists");

        await configuracoesApi.checklists.obter("c1");
        expect(chamada().caminho).toBe("/configuracoes/checklists/c1");

        const body = { nome: "Freios", tipo: "Inspection" as const, itens: [{ rotulo: "Pastilha" }] };
        await configuracoesApi.checklists.criar(body);
        expect(chamada()).toMatchObject({ caminho: "/configuracoes/checklists", opcoes: { method: "POST", body } });

        await configuracoesApi.checklists.atualizar("c1", body);
        expect(chamada()).toMatchObject({ caminho: "/configuracoes/checklists/c1", opcoes: { method: "PUT" } });

        // O backend ARQUIVA o modelo em uso; o verbo é DELETE, o efeito não é excluir.
        await configuracoesApi.checklists.arquivar("c1");
        expect(chamada()).toMatchObject({ caminho: "/configuracoes/checklists/c1", opcoes: { method: "DELETE" } });

        await configuracoesApi.checklists.restaurarPadrao();
        expect(chamada()).toMatchObject({ caminho: "/configuracoes/checklists/restaurar-padrao", opcoes: { method: "POST" } });
    });
});

describe("configuracoesKeys", () => {
    it("a chave do GET é A MESMA do useSettings da fundação", () => {
        // Sem isto a tela salvaria e o resto do app (menus, flags, campos escondidos) continuaria
        // com o estado antigo até um recarregamento.
        expect(configuracoesKeys.tudo("t1")).toEqual(settingsQueryKey("t1"));
        expect(configuracoesKeys.tudo(null)).toEqual(settingsQueryKey(null));
    });

    it("toda chave começa com [\"configuracoes\", tenantId] (CONTEXTO §5.2)", () => {
        const chaves = [
            configuracoesKeys.todas("t1"),
            configuracoesKeys.tudo("t1"),
            configuracoesKeys.baias("t1"),
            configuracoesKeys.horarios("t1"),
            configuracoesKeys.checklists("t1"),
        ];
        for (const chave of chaves) {
            expect(chave[0]).toBe("configuracoes");
            expect(chave[1]).toBe("t1");
        }
        // Invalidar o prefixo tem de alcançar as sub-chaves: elas o estendem.
        expect(configuracoesKeys.baias("t1").slice(0, 2)).toEqual(configuracoesKeys.todas("t1"));
    });

    it("tenant ausente vira null, para não cruzar cache entre oficinas", () => {
        expect(configuracoesKeys.baias(undefined)).toEqual(["configuracoes", null, "baias"]);
    });
});
