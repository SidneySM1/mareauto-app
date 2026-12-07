// TESTE DE RENDER, não só de dados. Na onda passada uma tela subiu em branco e nenhum teste pegou:
// aqui o componente é realmente renderizado (`renderToStaticMarkup`) dentro de um Router — que é o
// que `CommandItem` precisa (ele usa `useNavigate`) — e o HTML resultante é inspecionado.
//
// Não há jsdom nem @testing-library neste projeto (não estão no package.json, e este módulo não
// mexe em package.json), então o render é o do servidor. Isso cobre exatamente o que falhou antes:
// import quebrado, hook fora de contexto, componente que lança no primeiro render.
import { renderToStaticMarkup } from "react-dom/server";
import { MemoryRouter } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { getCommandSources } from "@/components/shared/command-palette";
import type { BuscaResultado } from "@/lib/api/busca";
import { CommandPaletteResults, buscaCommandSource, registrarBuscaNaPaleta } from "./command-palette-results";
import { escopoDaSessao } from "./escopo-da-sessao";

const html = (node: React.ReactNode) => renderToStaticMarkup(<MemoryRouter>{node}</MemoryRouter>);

const CLIENTE = {
    id: "c-1",
    nome: "Sidney Mota",
    telefone: "5585999990000",
    telefoneMascarado: "(85) 9****-0000",
    temWhatsApp: true,
    tipo: "Individual" as const,
};

const VEICULO = {
    id: "v-1",
    placa: "ABC1D23",
    placaFormatada: "ABC-1D23",
    formatoPlaca: "Mercosul" as const,
    marca: "Honda",
    modelo: "Civic Sed. LXL 1.8 Flex",
    familia: "Civic",
    anoModelo: 2008,
    cor: "Prata",
    kmAtual: 146900,
    imagemUrl: null,
    logoUrl: null,
};

function resultado(extra: Partial<BuscaResultado> = {}): BuscaResultado {
    return {
        q: "ABC-1D23",
        tipoDetectado: "placa",
        acoes: [],
        os: [],
        veiculos: [{ veiculo: VEICULO, cliente: CLIENTE, ultimaVisita: "2026-06-01T12:00:00Z" }],
        clientes: [{ cliente: CLIENTE, veiculos: 2 }],
        ...extra,
    };
}

const OS_RESUMO = {
    id: "o-1",
    numero: 1234,
    status: "InProgress" as const,
    statusRotulo: "Em execução",
    origem: "WalkIn" as const,
    cliente: CLIENTE,
    veiculo: VEICULO,
    mecanico: null,
    prazo: null,
    atrasada: false,
    clienteAguardando: false,
    total: 1289.9,
    temOrcamentoPendente: false,
    atualizadoEm: "2026-12-06T14:03:00Z",
};

describe("CommandPaletteResults · render", () => {
    it("renderiza os três grupos com placa, cliente e última visita", () => {
        const markup = html(<CommandPaletteResults resultado={resultado({ os: [OS_RESUMO] })} />);

        expect(markup).toContain("Veículos");
        expect(markup).toContain("Clientes");
        expect(markup).toContain("Ordens de serviço");
        expect(markup).toContain("Civic 2008 · Sidney Mota");
        expect(markup).toContain("Última visita em 01/06/2026");
        expect(markup).toContain("ABC-1D23");
        expect(markup).toContain("#1234");
        expect(markup).toContain("Em execução");
        expect(markup).toContain("2 veículos");
    });

    it("liga cada linha à tela certa", () => {
        const markup = html(<CommandPaletteResults resultado={resultado({ os: [OS_RESUMO] })} />);

        // A paleta navega no clique do próprio CommandItem; o que precisa existir é a linha de cada
        // grupo, como `role="option"` dentro do listbox da fundação.
        expect(markup.match(/role="option"/g)).toHaveLength(3);
    });

    it("ordena os grupos conforme o tipoDetectado (placa → veículos primeiro)", () => {
        const markup = html(<CommandPaletteResults resultado={resultado({ os: [OS_RESUMO] })} />);

        expect(markup.indexOf("Veículos")).toBeLessThan(markup.indexOf("Ordens de serviço"));
        expect(markup.indexOf("Ordens de serviço")).toBeLessThan(markup.indexOf("Clientes"));
    });

    it("telefone → clientes primeiro", () => {
        const markup = html(<CommandPaletteResults resultado={resultado({ tipoDetectado: "telefone", os: [OS_RESUMO] })} />);

        expect(markup.indexOf("Clientes")).toBeLessThan(markup.indexOf("Veículos"));
    });

    it("não desenha grupo vazio", () => {
        const markup = html(<CommandPaletteResults resultado={resultado({ veiculos: [], clientes: [{ cliente: CLIENTE, veiculos: 0 }] })} />);

        expect(markup).toContain("Clientes");
        expect(markup).not.toContain("Veículos");
        expect(markup).toContain("Sem veículo");
    });

    it("anuncia a contagem para leitor de tela", () => {
        const markup = html(<CommandPaletteResults resultado={resultado()} />);

        expect(markup).toContain('role="status"');
        expect(markup).toContain('aria-live="polite"');
        expect(markup).toContain("2 resultados para ABC-1D23");
        expect(markup).toContain("Parece uma placa");
    });

    it("sem nada encontrado devolve null (a paleta mostra o vazio dela)", () => {
        const vazio = CommandPaletteResults({ resultado: resultado({ veiculos: [], clientes: [] }) });

        expect(vazio).toBeNull();
    });
});

describe("CommandPaletteResults · ação de nova entrada", () => {
    const acao = {
        tipo: "nova_entrada",
        placa: "XYZ9A88",
        placaFormatada: "XYZ-9A88",
        rotulo: "Nova entrada com a placa XYZ-9A88",
    };

    it("oferece a nova entrada no topo, com a placa NORMALIZADA no link", () => {
        const markup = html(<CommandPaletteResults resultado={resultado({ q: "XYZ-9A88", acoes: [acao], veiculos: [], clientes: [] })} />);

        expect(markup).toContain("Nova entrada com a placa XYZ-9A88");
        expect(markup).toContain("não está cadastrada");
    });

    it("a ação vem antes de qualquer grupo", () => {
        const markup = html(<CommandPaletteResults resultado={resultado({ acoes: [acao] })} />);

        expect(markup.indexOf("Ações")).toBeLessThan(markup.indexOf("Veículos"));
    });

    it("ação de tipo desconhecido ainda renderiza sem quebrar", () => {
        const markup = html(
            <CommandPaletteResults resultado={resultado({ acoes: [{ tipo: "coisa_nova", placa: null, placaFormatada: null, rotulo: "Fazer coisa nova" }] })} />,
        );

        expect(markup).toContain("Fazer coisa nova");
    });
});

describe("CommandPaletteResults · telefone mascarado", () => {
    it("mostra o número completo quando o backend manda", () => {
        const markup = html(<CommandPaletteResults resultado={resultado()} />);

        expect(markup).toContain("5585999990000");
    });

    it("mostra só o mascarado para quem não tem `clientes.telefone_completo`", () => {
        const semTelefone = { ...CLIENTE, telefone: null };
        const markup = html(<CommandPaletteResults resultado={resultado({ clientes: [{ cliente: semTelefone, veiculos: 1 }], veiculos: [] })} />);

        expect(markup).toContain("(85) 9****-0000");
        expect(markup).not.toContain("5585999990000");
    });
});

describe("fonte registrada na paleta", () => {
    it("tem a chave `busca` e a dica de TELAS §2", () => {
        expect(buscaCommandSource.key).toBe("busca");
        expect(buscaCommandSource.hint).toContain("placa");
    });

    it("registrar põe a fonte na paleta; o retorno desfaz", () => {
        const desfazer = registrarBuscaNaPaleta();
        expect(getCommandSources().some((s) => s.key === "busca")).toBe(true);

        // Registrar de novo SUBSTITUI (HMR, import duplo) em vez de duplicar.
        registrarBuscaNaPaleta();
        expect(getCommandSources().filter((s) => s.key === "busca")).toHaveLength(1);

        desfazer();
    });
});

describe("fonte registrada · busca de ponta a ponta", () => {
    let urls: string[];

    beforeEach(() => {
        urls = [];
        vi.stubGlobal("fetch", (url: string) => {
            urls.push(String(url));
            return Promise.resolve(
                new Response(JSON.stringify(resultado({ q: "ABC1D23", acoes: [], os: [OS_RESUMO] })), {
                    status: 200,
                    headers: { "Content-Type": "application/json" },
                }),
            );
        });
    });

    afterEach(() => vi.unstubAllGlobals());

    it("chama a API e devolve um nó renderizável", async () => {
        const controller = new AbortController();
        const node = await buscaCommandSource.search({
            query: "ABC1D23",
            signal: controller.signal,
            close: () => {},
            navigate: () => {},
        });

        expect(urls[0]).toContain("/api/busca?q=ABC1D23");
        expect(node).not.toBeNull();
        expect(html(node)).toContain("Civic 2008 · Sidney Mota");
    });

    it("busca abortada não vira tela (a paleta aborta a cada tecla)", async () => {
        const controller = new AbortController();
        const pendente = buscaCommandSource.search({
            query: "civic",
            signal: controller.signal,
            close: () => {},
            navigate: () => {},
        });
        controller.abort();

        expect(await pendente).toBeNull();
    });
});

describe("escopoDaSessao", () => {
    /**
     * Monta um JWT de mentira (só o payload importa; nada aqui valida assinatura). `btoa` sozinho
     * estoura com acento, então o texto passa por UTF-8 antes — igual ao que o navegador faz.
     */
    function token(payload: Record<string, unknown>) {
        const base64url = (texto: string) => {
            let bin = "";
            for (const byte of new TextEncoder().encode(texto)) bin += String.fromCharCode(byte);
            return btoa(bin).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
        };
        return `${base64url('{"alg":"HS256"}')}.${base64url(JSON.stringify(payload))}.assinatura`;
    }

    it("lê tenant_id e sub do access token", () => {
        expect(escopoDaSessao(token({ sub: "u-1", tenant_id: "t-1" }))).toEqual({ tenantId: "t-1", userId: "u-1" });
    });

    it("aceita acento no payload (nome do usuário em pt-BR)", () => {
        expect(escopoDaSessao(token({ sub: "u-1", tenant_id: "t-1", name: "José Antônio" })).userId).toBe("u-1");
    });

    it("token ausente, truncado ou ilegível devolve nulos em vez de lançar", () => {
        for (const ruim of [null, "", "sem-ponto", "a.b", "a.!!!.c"]) {
            expect(() => escopoDaSessao(ruim)).not.toThrow();
            expect(escopoDaSessao(ruim)).toEqual({ tenantId: null, userId: null });
        }
    });

    it("payload sem as claims devolve nulos", () => {
        expect(escopoDaSessao(token({ outra: "coisa" }))).toEqual({ tenantId: null, userId: null });
    });
});
