// Testes do service worker (`public/sw.js`).
//
// POR QUE O TESTE NÃO FICA AO LADO DO ARQUIVO: tudo que está em `public/` é copiado tal e qual
// para `dist/` pelo Vite. Um `public/sw.test.ts` iria para o servidor junto com o app. Então o
// teste mora aqui, ao lado de `pwa.ts`, que é a outra metade do mesmo assunto.
//
// COMO ELE CARREGA O WORKER: pega o ARQUIVO REAL (`?raw`, que o Vite entrega como texto) e avalia
// com `self`, `caches` e `fetch` como parâmetros — que sombreiam os globais que não existem no
// Node. Testar uma cópia da lógica não pegaria defeito nenhum: o que quebra em produção é o
// arquivo publicado, não o que foi copiado para o teste.
import { beforeEach, describe, expect, it, vi } from "vitest";
import codigoDoSw from "../../public/sw.js?raw";

const ORIGEM = "https://oficina.exemplo.com.br";

type Estrategia = "passar" | "rede-sem-cache" | "casca" | "revalidando";

interface RespostaFalsa {
    ok: boolean;
    type: string;
    corpo: string;
    clone: () => RespostaFalsa;
}

/** `new Response()` do Node nasce com `type: "default"`; no navegador, mesma origem é `"basic"`. */
function resposta(corpo: string, { ok = true, type = "basic" } = {}): RespostaFalsa {
    const r: RespostaFalsa = { ok, type, corpo, clone: () => ({ ...r }) };
    return r;
}

function pedido(caminho: string, extras: { method?: string; mode?: string; destination?: string } = {}) {
    return {
        url: caminho.startsWith("http") ? caminho : ORIGEM + caminho,
        method: extras.method ?? "GET",
        mode: extras.mode ?? "no-cors",
        destination: extras.destination ?? "",
    };
}

function chave(alvo: unknown): string {
    return typeof alvo === "string" ? alvo : ((alvo as { url?: string }).url ?? String(alvo));
}

interface CacheFalso {
    match: (alvo: unknown) => Promise<unknown>;
    put: (alvo: unknown, valor: unknown) => Promise<void>;
}

function criarCaches() {
    const guardados = new Map<string, Map<string, unknown>>();
    const apagados: string[] = [];
    const aberturas: string[] = [];

    return {
        guardados,
        apagados,
        aberturas,
        async open(nome: string): Promise<CacheFalso> {
            aberturas.push(nome);
            if (!guardados.has(nome)) guardados.set(nome, new Map());
            const mapa = guardados.get(nome)!;
            return {
                match: async (alvo: unknown) => mapa.get(chave(alvo)),
                put: async (alvo: unknown, valor: unknown) => {
                    mapa.set(chave(alvo), valor);
                },
            };
        },
        async keys(): Promise<string[]> {
            return [...guardados.keys()];
        },
        async delete(nome: string): Promise<boolean> {
            apagados.push(nome);
            return guardados.delete(nome);
        },
    };
}

interface InternoDoSw {
    VERSAO: string;
    NOME_DO_CACHE: string;
    PREFIXO_DO_CACHE: string;
    CASCA: string;
    PRE_CACHE: string[];
    MENSAGEM_ATUALIZAR: string;
    escolherEstrategia: (p: { url: string; metodo?: string; modo?: string; destino?: string }, origem: string) => Estrategia;
}

/** Avalia `public/sw.js` num escopo de mentira e devolve o que ele registrou. */
function carregarSw(rede: (alvo: unknown) => Promise<unknown>) {
    const ouvintes = new Map<string, (evento: never) => void>();
    const caches = criarCaches();
    const skipWaiting = vi.fn();
    const claim = vi.fn().mockResolvedValue(undefined);

    const escopo = {
        location: { origin: ORIGEM },
        addEventListener: (tipo: string, ouvinte: (evento: never) => void) => void ouvintes.set(tipo, ouvinte),
        skipWaiting,
        clients: { claim },
    } as Record<string, unknown>;

    const rodar = new Function("self", "caches", "fetch", codigoDoSw);
    rodar(escopo, caches, rede);

    const disparar = <T>(tipo: string, evento: T) => (ouvintes.get(tipo) as unknown as (e: T) => void)(evento);
    return { caches, skipWaiting, claim, disparar, interno: escopo.__swMareAuto as InternoDoSw };
}

/** Um `FetchEvent` do tamanho do que o worker usa. */
function eventoDeFetch(request: unknown) {
    const esperas: unknown[] = [];
    let resposta: Promise<unknown> | undefined;
    return {
        request,
        esperas,
        respondWith: (p: Promise<unknown>) => void (resposta = p),
        waitUntil: (p: unknown) => void esperas.push(p),
        get resposta() {
            return resposta;
        },
    };
}

/** Um `ExtendableEvent` (install/activate): só o `waitUntil`. */
function eventoEstendido() {
    const esperas: unknown[] = [];
    return { esperas, waitUntil: (p: unknown) => void esperas.push(p) };
}

describe("escolherEstrategia", () => {
    const { interno } = carregarSw(async () => resposta("x"));
    const decidir = (caminho: string, extras: { metodo?: string; modo?: string; destino?: string } = {}) =>
        interno.escolherEstrategia({ url: caminho.startsWith("http") ? caminho : ORIGEM + caminho, ...extras }, ORIGEM);

    it("manda /api pela rede e fora do cache", () => {
        expect(decidir("/api/os")).toBe("rede-sem-cache");
        expect(decidir("/api/os/123?aba=orcamento")).toBe("rede-sem-cache");
        expect(decidir("/api")).toBe("rede-sem-cache");
        expect(decidir("/api/public/os/abc")).toBe("rede-sem-cache");
    });

    // "/api" como PREFIXO DE TEXTO pegaria rota que não é da API. A regra é o SEGMENTO.
    it("não confunde uma rota que só começa com as letras de /api", () => {
        expect(decidir("/apiario/relatorio")).toBe("revalidando");
        expect(decidir("/apice.js")).toBe("revalidando");
    });

    it("não encosta em gravação (qualquer método fora de GET)", () => {
        expect(decidir("/api/os", { metodo: "POST" })).toBe("passar");
        expect(decidir("/assets/app-a1b2c3d4.js", { metodo: "POST" })).toBe("passar");
        expect(decidir("/os/1/fotos", { metodo: "PUT" })).toBe("passar");
        expect(decidir("/os/1", { metodo: "delete" })).toBe("passar");
    });

    it("não encosta em outra origem nem no próprio worker", () => {
        expect(decidir("https://fonts.googleapis.com/css2?family=Inter")).toBe("passar");
        expect(decidir("https://fonts.gstatic.com/s/inter/v1/a.woff2")).toBe("passar");
        expect(decidir("/sw.js")).toBe("passar");
    });

    it("navegação cai na casca", () => {
        expect(decidir("/", { modo: "navigate" })).toBe("casca");
        expect(decidir("/os/1234", { modo: "navigate" })).toBe("casca");
        expect(decidir("/p/os/token-do-cliente", { modo: "navigate" })).toBe("casca");
        expect(decidir("/radar", { destino: "document" })).toBe("casca");
    });

    it("asset com hash do Vite e arquivo de marca ficam em stale-while-revalidate", () => {
        expect(decidir("/assets/index-a1b2c3d4.js")).toBe("revalidando");
        expect(decidir("/assets/index-a1b2c3d4.css")).toBe("revalidando");
        expect(decidir("/icons/icone-192.png")).toBe("revalidando");
        expect(decidir("/manifest.webmanifest")).toBe("revalidando");
    });

    // Com uma origem válida como base, `new URL` resolve qualquer bobagem como caminho relativo —
    // o que importa é que nada disso escapa para "rede-sem-cache". O `catch` existe para o caso de
    // a BASE não ser URL, e aí o worker sai de fininho em vez de estourar em TODA requisição.
    it("texto estranho vira caminho do próprio domínio; base inválida faz o worker passar reto", () => {
        expect(interno.escolherEstrategia({ url: "::isto não é uma URL::" }, ORIGEM)).toBe("revalidando");
        expect(interno.escolherEstrategia({ url: `${ORIGEM}::quebrada::` }, ORIGEM)).toBe("passar");
        expect(interno.escolherEstrategia({ url: "/api/os" }, "isto-não-é-uma-origem")).toBe("passar");
    });
});

describe("a regra do /api", () => {
    // Este é O teste do arquivo. Se um dia alguém "melhorar" o worker cacheando a API para o app
    // abrir mais rápido, é aqui que aparece: o pátio mostraria carro que já saiu.
    it("nem responde a /api — a requisição vai inteira para o navegador e nenhum cache é aberto", () => {
        const rede = vi.fn(async () => resposta("não deveria ser chamado"));
        const carga = carregarSw(rede);

        for (const alvo of [pedido("/api/os"), pedido("/api/radar/fila"), pedido("/api/os", { method: "POST" })]) {
            const evento = eventoDeFetch(alvo);
            carga.disparar("fetch", evento);
            expect(evento.resposta).toBeUndefined();
        }

        expect(carga.caches.aberturas).toEqual([]);
        expect([...carga.caches.guardados.keys()]).toEqual([]);
        expect(rede).not.toHaveBeenCalled();
    });
});

describe("stale-while-revalidate dos assets", () => {
    let rede: ReturnType<typeof vi.fn>;
    let carga: ReturnType<typeof carregarSw>;

    beforeEach(() => {
        rede = vi.fn(async () => resposta("da rede"));
        carga = carregarSw(rede as unknown as (alvo: unknown) => Promise<unknown>);
    });

    it("responde do cache na hora e revalida por trás", async () => {
        const alvo = pedido("/assets/index-a1b2c3d4.js");
        const cache = await carga.caches.open(carga.interno.NOME_DO_CACHE);
        await cache.put(alvo, resposta("do cache"));

        const evento = eventoDeFetch(alvo);
        carga.disparar("fetch", evento);
        const resultado = (await evento.resposta) as RespostaFalsa;

        expect(resultado.corpo).toBe("do cache");
        // Sem o waitUntil o navegador pode matar o worker antes de a revalidação terminar, e o app
        // ficaria preso para sempre na primeira versão baixada.
        expect(evento.esperas).toHaveLength(1);
        await Promise.all(evento.esperas);
        expect(rede).toHaveBeenCalledTimes(1);
        expect(((await cache.match(alvo)) as RespostaFalsa).corpo).toBe("da rede");
    });

    it("sem nada no cache, busca na rede e guarda", async () => {
        const alvo = pedido("/assets/index-a1b2c3d4.js");
        const evento = eventoDeFetch(alvo);
        carga.disparar("fetch", evento);

        expect(((await evento.resposta) as RespostaFalsa).corpo).toBe("da rede");
        const cache = await carga.caches.open(carga.interno.NOME_DO_CACHE);
        expect(((await cache.match(alvo)) as RespostaFalsa).corpo).toBe("da rede");
    });

    it("não guarda resposta que não veio inteira (404)", async () => {
        const quebrada = carregarSw(async () => resposta("não achei", { ok: false }));
        const alvo = pedido("/assets/some-a1b2c3d4.js");
        const evento = eventoDeFetch(alvo);
        quebrada.disparar("fetch", evento);
        await evento.resposta;

        const cache = await quebrada.caches.open(quebrada.interno.NOME_DO_CACHE);
        expect(await cache.match(alvo)).toBeUndefined();
    });

    it("sem rede e sem cache devolve 504 em vez de estourar", async () => {
        const semRede = carregarSw(async () => {
            throw new TypeError("Failed to fetch");
        });
        const evento = eventoDeFetch(pedido("/assets/index-a1b2c3d4.js"));
        semRede.disparar("fetch", evento);

        expect(((await evento.resposta) as Response).status).toBe(504);
    });
});

describe("navegação", () => {
    it("com rede: responde da rede e renova a casca guardada", async () => {
        const carga = carregarSw(async () => resposta("<html>novo</html>"));
        const evento = eventoDeFetch(pedido("/os/1234", { mode: "navigate" }));
        carga.disparar("fetch", evento);
        await evento.resposta;

        const cache = await carga.caches.open(carga.interno.NOME_DO_CACHE);
        expect(((await cache.match(carga.interno.CASCA)) as RespostaFalsa).corpo).toBe("<html>novo</html>");
    });

    it("sem rede: devolve a casca que estava guardada", async () => {
        const carga = carregarSw(async () => {
            throw new TypeError("Failed to fetch");
        });
        const cache = await carga.caches.open(carga.interno.NOME_DO_CACHE);
        await cache.put(carga.interno.CASCA, resposta("<html>casca</html>"));

        const evento = eventoDeFetch(pedido("/os/1234", { mode: "navigate" }));
        carga.disparar("fetch", evento);

        expect(((await evento.resposta) as RespostaFalsa).corpo).toBe("<html>casca</html>");
    });

    it("sem rede e sem casca: página de aviso, não erro do navegador", async () => {
        const carga = carregarSw(async () => {
            throw new TypeError("Failed to fetch");
        });
        const evento = eventoDeFetch(pedido("/", { mode: "navigate" }));
        carga.disparar("fetch", evento);
        const resultado = (await evento.resposta) as Response;

        expect(resultado.status).toBe(503);
        expect(await resultado.text()).toContain("Sem conexão");
    });
});

describe("instalação", () => {
    it("guarda a casca e NÃO assume o controle sozinho", async () => {
        const carga = carregarSw(async (alvo) => resposta(`conteúdo de ${chave(alvo)}`));
        const evento = eventoEstendido();
        carga.disparar("install", evento);
        await Promise.all(evento.esperas);

        const cache = await carga.caches.open(carga.interno.NOME_DO_CACHE);
        for (const caminho of carga.interno.PRE_CACHE) expect(await cache.match(caminho)).toBeDefined();

        // A trava do check-in com fotos: trocar o worker na hora recarregaria a página.
        expect(carga.skipWaiting).not.toHaveBeenCalled();
    });

    it("um arquivo que falta não derruba a instalação inteira", async () => {
        const carga = carregarSw(async (alvo) => {
            if (chave(alvo).includes("logo-escuro")) throw new TypeError("404");
            return resposta("ok");
        });
        const evento = eventoEstendido();
        carga.disparar("install", evento);

        await expect(Promise.all(evento.esperas)).resolves.toBeDefined();
        const cache = await carga.caches.open(carga.interno.NOME_DO_CACHE);
        expect(await cache.match(carga.interno.CASCA)).toBeDefined();
    });
});

describe("ativação", () => {
    it("apaga só as versões antigas do nosso cache", async () => {
        const carga = carregarSw(async () => resposta("x"));
        await carga.caches.open(`${carga.interno.PREFIXO_DO_CACHE}v0`);
        await carga.caches.open(carga.interno.NOME_DO_CACHE);
        await carga.caches.open("outra-ferramenta-na-mesma-origem");

        const evento = eventoEstendido();
        carga.disparar("activate", evento);
        await Promise.all(evento.esperas);

        expect(carga.caches.apagados).toEqual([`${carga.interno.PREFIXO_DO_CACHE}v0`]);
        expect(carga.claim).toHaveBeenCalled();
    });

    it("o nome do cache carrega a versão", () => {
        const { interno } = carregarSw(async () => resposta("x"));
        expect(interno.NOME_DO_CACHE).toBe(interno.PREFIXO_DO_CACHE + interno.VERSAO);
    });
});

describe("mensagem da UI", () => {
    it('só "atualizar agora" troca o worker', () => {
        const carga = carregarSw(async () => resposta("x"));

        carga.disparar("message", { data: { tipo: "outra-coisa" } });
        carga.disparar("message", { data: undefined });
        expect(carga.skipWaiting).not.toHaveBeenCalled();

        carga.disparar("message", { data: { tipo: carga.interno.MENSAGEM_ATUALIZAR } });
        expect(carga.skipWaiting).toHaveBeenCalledTimes(1);
    });
});
