// Contrato do cliente de API dos níveis (API §25) e as duas regras de negócio que moram no front.
//
// O que se verifica aqui:
//
//  1. MÉTODO, CAMINHO e CORPO de cada chamada — o que o backend recebe. O `request` é trocado por um
//     espião; a resposta não importa.
//  2. A LEITURA TOLERANTE. Campo de lista que volta `null` é o defeito que derruba a tela inteira
//     num `.map` sem erro de compilação (a tela de Lembretes subiu em branco por isso). Cada
//     normalizador é testado com a resposta QUEBRADA, não só com a bonita.
//  3. O MELHOR DOS DOIS (NIVEIS §2.4). `resolverBeneficios` nunca soma degrau com Cliente+: somar
//     daria 25% de desconto para quem é Ouro e Cliente+ sem ninguém ter decidido isso.
//  4. As CHAVES DE CACHE no formato ["niveis", tenantId, …] (CONTEXTO §5.2).
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ApiError } from "@/lib/api/client";

type ArgsDoRequest = [caminho: string, opcoes?: Record<string, unknown>];

const request = vi.fn<(...args: ArgsDoRequest) => Promise<unknown>>(() => Promise.resolve({}));

// A fábrica do `vi.mock` é içada acima dos imports: devolve uma seta que só olha `request` na HORA
// DA CHAMADA. Devolver `request` direto cairia na zona morta do `const`.
vi.mock("@/lib/api/client", async (importOriginal) => {
    const original = await importOriginal<typeof import("@/lib/api/client")>();
    return { ...original, request: (...args: ArgsDoRequest) => request(...args) };
});

const {
    BENEFICIOS_VAZIOS,
    REGRA_OPERADORES,
    beneficiosDaApi,
    beneficiosParaApi,
    contarCondicoes,
    doClienteConfig,
    doEquipeConfig,
    doNivelDoCliente,
    doQuedaPendente,
    doRegra,
    doSimulacao,
    efeitosDaApi,
    moduloDesligado,
    niveisApi,
    niveisKeys,
    resolverBeneficios,
} = await import("@/lib/api/niveis");

/** Último par (caminho, opções) que o cliente mandou ao `request`. */
function chamada() {
    const chamadas = request.mock.calls;
    const ultima = chamadas[chamadas.length - 1];
    return { caminho: ultima[0], opcoes: ultima[1] ?? {} };
}

beforeEach(() => request.mockClear());

describe("niveisApi · caminhos e métodos (API §25)", () => {
    it("as duas réguas são GET em /cliente/config e /equipe/config", async () => {
        await niveisApi.clienteConfig();
        expect(chamada().caminho).toBe("/niveis/cliente/config");
        expect(chamada().opcoes.method).toBeUndefined();

        await niveisApi.equipeConfig();
        expect(chamada().caminho).toBe("/niveis/equipe/config");
    });

    it("a escada vai INTEIRA num PUT (renomear, reordenar e mexer no número é uma edição só)", async () => {
        await niveisApi.salvarDegraus({
            degraus: [
                { id: "d1", nome: "Cliente", ordem: 1, cor: "cinza", regras: null, beneficios: {}, ativo: true },
                { id: null, nome: "Prata", ordem: 2, cor: "slate", regras: { modo: "e", condicoes: [] }, beneficios: {}, ativo: true },
            ],
        });

        const c = chamada();
        expect(c.caminho).toBe("/niveis/cliente/degraus");
        expect(c.opcoes.method).toBe("PUT");
        expect((c.opcoes.body as { degraus: unknown[] }).degraus).toHaveLength(2);
    });

    it("a marca Cliente+ tem rota PRÓPRIA (não é um degrau)", async () => {
        await niveisApi.salvarVip({ ligado: true, automaticoLigado: false, nome: "Cliente+" });
        const c = chamada();
        expect(c.caminho).toBe("/niveis/cliente/vip");
        expect(c.opcoes.method).toBe("PUT");
        expect(c.opcoes.body).toEqual({ ligado: true, automaticoLigado: false, nome: "Cliente+" });
    });

    it("simular é POST e manda escada E marca no mesmo corpo, sem salvar", async () => {
        await niveisApi.simular({
            degraus: [{ id: "d1", nome: "Cliente", ordem: 1, cor: null, regras: null, beneficios: {}, ativo: true }],
            vip: { ligado: true },
        });

        const c = chamada();
        expect(c.caminho).toBe("/niveis/cliente/simular");
        expect(c.opcoes.method).toBe("POST");
        const body = c.opcoes.body as { degraus: unknown[]; vip: unknown };
        expect(body.degraus).toHaveLength(1);
        expect(body.vip).toEqual({ ligado: true });
    });

    it("equipe: níveis, mural, recálculo e aplicação de nível", async () => {
        await niveisApi.salvarNiveisDaEquipe({ niveis: [{ id: "n1", nome: "Auxiliar", ordem: 1, cor: null, requisitos: null, efeitos: {}, ativo: true }] });
        expect(chamada().caminho).toBe("/niveis/equipe/niveis");
        expect(chamada().opcoes.method).toBe("PUT");

        await niveisApi.salvarRanking(true);
        expect(chamada().caminho).toBe("/niveis/equipe/ranking");
        expect(chamada().opcoes.body).toEqual({ publico: true });

        await niveisApi.recalcular();
        expect(chamada().caminho).toBe("/niveis/recalcular");
        expect(chamada().opcoes.method).toBe("POST");

        await niveisApi.aplicarNivelDaEquipe("u1", { nivelId: "n2", motivo: "conversado em 05/12" });
        expect(chamada().caminho).toBe("/niveis/equipe/u1/nivel");
        expect(chamada().opcoes.body).toEqual({ nivelId: "n2", motivo: "conversado em 05/12" });
    });

    it("ficha do cliente: fixar degrau na mão, soltar e marcar/desmarcar a marca", async () => {
        await niveisApi.cliente("c1");
        expect(chamada().caminho).toBe("/niveis/clientes/c1");

        await niveisApi.fixarDegrau("c1", { degrauId: "d3", motivo: "cliente antigo da casa", ate: "2027-01-31" });
        expect(chamada().caminho).toBe("/niveis/clientes/c1/degrau");
        expect(chamada().opcoes.method).toBe("POST");

        await niveisApi.soltarDegrau("c1");
        expect(chamada().caminho).toBe("/niveis/clientes/c1/degrau");
        expect(chamada().opcoes.method).toBe("DELETE");

        // `marcar: false` é DESMARCAR e manter desmarcado — a decisão humana fica gravada.
        await niveisApi.marcarVip("c1", { marcar: false, motivo: "pediu para sair do programa" });
        expect(chamada().caminho).toBe("/niveis/clientes/c1/vip");
        expect(chamada().opcoes.body).toEqual({ marcar: false, motivo: "pediu para sair do programa" });
    });

    it("pendentes aceita lista crua e lista embrulhada em {itens}", async () => {
        request.mockResolvedValueOnce([{ userId: "u1", nome: "Ana", motivo: "caiu a aderência" }]);
        expect(await niveisApi.equipePendentes()).toHaveLength(1);

        request.mockResolvedValueOnce({
            itens: [
                { userId: "u2", nome: "Bia" },
                { userId: "u3", nome: "Caio" },
            ],
        });
        expect(await niveisApi.equipePendentes()).toHaveLength(2);

        // Resposta sem nada reconhecível não pode virar `undefined.map`.
        request.mockResolvedValueOnce(null);
        expect(await niveisApi.equipePendentes()).toEqual([]);
    });

    it("a lista da equipe sobrevive a uma resposta que não é lista", async () => {
        request.mockResolvedValueOnce({ erro: "qualquer coisa" });
        expect(await niveisApi.equipe()).toEqual([]);
    });
});

describe("leitura tolerante (o campo null que derruba a tela)", () => {
    it("config do cliente com TODAS as listas nulas ainda devolve listas vazias", () => {
        const config = doClienteConfig({ ligado: true, degraus: null, vip: null, metricas: null, calculadoEm: null });

        expect(config.degraus).toEqual([]);
        expect(config.metricas).toEqual([]);
        expect(config.vip.nome).toBe("Cliente+");
        expect(config.vip.beneficios.cortesias).toEqual([]);
        // O automático NASCE DESLIGADO: resposta sem o campo não pode ligá-lo.
        expect(config.vip.automaticoLigado).toBe(false);
        expect(config.vip.carenciaDias).toBe(60);
    });

    it("config do cliente ordena os degraus pela ordem, não pela posição no JSON", () => {
        const config = doClienteConfig({
            degraus: [
                { id: "d3", nome: "Ouro", ordem: 3 },
                { id: "d1", nome: "Cliente", ordem: 1 },
                { id: "d2", nome: "Prata", ordem: 2 },
            ],
        });
        expect(config.degraus.map((d) => d.nome)).toEqual(["Cliente", "Prata", "Ouro"]);
    });

    it('degrau sem nome ganha um rótulo em vez de virar "undefined" na tela', () => {
        const config = doClienteConfig({ degraus: [{ id: "d1" }] });
        expect(config.degraus[0].nome).toBe("Degrau 1");
        expect(config.degraus[0].ativo).toBe(true);
    });

    it("métrica sem rótulo cai no nome do campo, e tipo desconhecido vira número", () => {
        const config = doClienteConfig({ metricas: [{ campo: "servicos12m", tipo: "sei-la" }] });
        expect(config.metricas[0].rotulo).toBe("servicos12m");
        expect(config.metricas[0].tipo).toBe("numero");
    });

    it("faixa da métrica da equipe vem como par ou como objeto, e as duas formas são lidas", () => {
        const comLista = doEquipeConfig({ metricas: [{ campo: "aderencia", rotulo: "Aderência", tipo: "percentual", faixa: [80, 120] }] });
        expect(comLista.metricas[0].faixa).toEqual({ de: 80, ate: 120 });

        const comObjeto = doEquipeConfig({ metricas: [{ campo: "aderencia", rotulo: "Aderência", tipo: "percentual", faixa: { de: 90, ate: 110 } }] });
        expect(comObjeto.metricas[0].faixa).toEqual({ de: 90, ate: 110 });

        expect(doEquipeConfig({ metricas: [{ campo: "x", faixa: null }] }).metricas[0].faixa).toBeNull();
    });

    it("simulação sem `de` e sem `vip` não quebra", () => {
        const s = doSimulacao({ degraus: [{ nome: "Prata", ordem: 2, clientes: 7, de: null }] });
        expect(s.degraus[0].de).toEqual([]);
        expect(s.vip).toBeNull();
    });

    it("ficha do cliente sem benefício, sem histórico e sem métricas", () => {
        const ficha = doNivelDoCliente({ degrau: null, vip: null, beneficios: null, metricas: null, historico: null });
        expect(ficha.beneficios).toEqual([]);
        expect(ficha.historico).toEqual([]);
        expect(ficha.vip.marcado).toBe(false);
        expect(ficha.manual).toBeNull();
    });

    it("queda pendente aceita os dois nomes de campo que o contrato não fechou", () => {
        const comDe = doQuedaPendente({ userId: "u1", nome: "Ana", de: { nome: "Mecânico II", ordem: 2 }, para: { nome: "Mecânico I", ordem: 1 } });
        expect(comDe.de?.nome).toBe("Mecânico II");

        const comDeNivel = doQuedaPendente({ pessoa: { id: "u2", nome: "Bia" }, deNivel: { nome: "Especialista", ordem: 3 } });
        expect(comDeNivel.userId).toBe("u2");
        expect(comDeNivel.nome).toBe("Bia");
        expect(comDeNivel.de?.nome).toBe("Especialista");
    });
});

describe("regra (formato do avaliador do backend)", () => {
    it("lê grupo, condição solta e lixo", () => {
        const grupo = doRegra({
            modo: "ou",
            condicoes: [
                { campo: "servicos12m", op: ">=", valor: 3 },
                { campo: "valorGasto12m", op: ">=", valor: 2000 },
            ],
        });
        expect(grupo?.modo).toBe("ou");
        expect(grupo?.condicoes).toHaveLength(2);

        const solta = doRegra({ campo: "inadimplente", op: "=", valor: false });
        expect(solta?.campo).toBe("inadimplente");
        expect(solta?.valor).toBe(false);

        // `{}` e `null` são "sem regra" — que NÃO é "bate sempre" (NIVEIS §2.2).
        expect(doRegra({})).toBeNull();
        expect(doRegra(null)).toBeNull();
        expect(doRegra("regra")).toBeNull();
    });

    it('operador fora da lista do avaliador cai em "=" em vez de ir torto para o servidor', () => {
        expect(doRegra({ campo: "servicos12m", op: "entre", valor: 3 })?.op).toBe("=");
        expect(REGRA_OPERADORES).toEqual(["=", "!=", ">", ">=", "<", "<=", "contem"]);
    });

    it("conta as condições (e não os grupos), que é o que o avaliador limita", () => {
        expect(contarCondicoes(null)).toBe(0);
        expect(
            contarCondicoes({
                modo: "e",
                condicoes: [
                    { campo: "a", op: "=", valor: 1 },
                    {
                        modo: "ou",
                        condicoes: [
                            { campo: "b", op: "=", valor: 2 },
                            { campo: "c", op: "=", valor: 3 },
                        ],
                    },
                ],
            }),
        ).toBe(3);
    });
});

describe("benefícios", () => {
    it("lê objeto e lista de {chave, valor} — o contrato não fechou o formato", () => {
        const comObjeto = beneficiosDaApi({ descontoPercentual: 10, cortesias: ["Café", "Lavagem"], avisarSubida: true });
        expect(comObjeto.descontoPercentual).toBe(10);
        expect(comObjeto.cortesias).toEqual(["Café", "Lavagem"]);
        expect(comObjeto.avisarSubida).toBe(true);

        const comLista = beneficiosDaApi([
            { chave: "descontoPercentual", valor: 10 },
            { chave: "garantiaDias", valor: 30 },
        ]);
        expect(comLista.descontoPercentual).toBe(10);
        expect(comLista.garantiaDias).toBe(30);
        expect(comLista.cortesias).toEqual([]);
    });

    it("chave desconhecida vai para `extras` e VOLTA na gravação (não é apagada)", () => {
        // `modeloDeMensagemRadar` é benefício que o backend grava e esta tela não edita (NIVEIS
        // §1.4). Se o `PUT` o omitisse, salvar a régua o apagaria em silêncio.
        const b = beneficiosDaApi({ descontoPercentual: 10, modeloDeMensagemRadar: "radar-ouro" });
        expect(b.extras).toEqual({ modeloDeMensagemRadar: "radar-ouro" });
        expect(beneficiosParaApi(b).modeloDeMensagemRadar).toBe("radar-ouro");
        expect(beneficiosParaApi(b).descontoPercentual).toBe(10);
    });

    it("o nome antigo do campo de garantia continua sendo lido, e sai pelo novo", () => {
        const b = beneficiosDaApi({ garantiaDiasExtra: 30, garantiaKmExtra: 2000 });
        expect(b.garantiaDias).toBe(30);
        expect(b.garantiaKm).toBe(2000);
        expect(beneficiosParaApi(b)).toMatchObject({ garantiaDias: 30, garantiaKm: 2000 });
        expect(beneficiosParaApi(b).garantiaDiasExtra).toBeUndefined();
    });

    it("cortesia vazia não entra na lista", () => {
        const b = beneficiosDaApi({ cortesias: ["Café", "", "   "] });
        expect(b.cortesias).toEqual(["Café"]);
        expect(Object.keys(b).sort()).toEqual(Object.keys(BENEFICIOS_VAZIOS).sort());
    });

    it("escrita é o espelho da leitura (ida e volta sem perder campo)", () => {
        const original = { ...BENEFICIOS_VAZIOS, descontoPercentual: 12.5, garantiaKm: 2000, cortesias: ["Leva-e-traz"], avisarSubida: true };
        expect(beneficiosDaApi(beneficiosParaApi(original))).toEqual(original);
    });

    it("efeitos da equipe também aceitam as duas formas", () => {
        expect(efeitosDaApi({ comissaoPercentual: 2, podeMarcarProntoSemConferencia: true }).comissaoPercentual).toBe(2);
        expect(efeitosDaApi([{ chave: "limiteDeDesconto", valor: 5 }]).limiteDeDesconto).toBe(5);
        expect(efeitosDaApi(null).podeMarcarProntoSemConferencia).toBe(false);
        expect(efeitosDaApi({ pesoNaAtribuicao: 20 }).pesoNaAtribuicao).toBe(20);
    });
});

describe("resolverBeneficios · o melhor dos dois, NUNCA a soma (NIVEIS §2.4)", () => {
    const degrauOuro = { ...BENEFICIOS_VAZIOS, descontoPercentual: 10, garantiaDias: 30, pesoRadar: 2, cortesias: ["Café"] };
    const marca = { ...BENEFICIOS_VAZIOS, descontoPercentual: 15, garantiaKm: 2000, cortesias: ["Leva-e-traz", "café"] };

    it("desconto é o MAIOR dos dois e diz que veio da marca — não 25%", () => {
        const resolvido = resolverBeneficios(degrauOuro, marca);
        const desconto = resolvido.find((b) => b.chave === "descontoPercentual");
        expect(desconto?.valor).toBe(15);
        expect(desconto?.fonte).toBe("vip");
    });

    it("dias e km são resolvidos cada um por si", () => {
        const resolvido = resolverBeneficios(degrauOuro, marca);
        expect(resolvido.find((b) => b.chave === "garantiaDias")).toMatchObject({ valor: 30, fonte: "degrau" });
        expect(resolvido.find((b) => b.chave === "garantiaKm")).toMatchObject({ valor: 2000, fonte: "vip" });
    });

    it("cortesias são a UNIÃO das duas listas, sem repetir (e sem diferenciar caixa)", () => {
        const cortesias = resolverBeneficios(degrauOuro, marca).find((b) => b.chave === "cortesias");
        expect(cortesias?.valor).toEqual(["Café", "Leva-e-traz"]);
    });

    it("empate credita o DEGRAU: a marca só aparece quando acrescenta algo", () => {
        const iguais = { ...BENEFICIOS_VAZIOS, descontoPercentual: 10 };
        const resolvido = resolverBeneficios(iguais, iguais);
        expect(resolvido.find((b) => b.chave === "descontoPercentual")).toMatchObject({ valor: 10, fonte: "degrau" });
    });

    it("sem marca, o efetivo é o do degrau; sem benefício nenhum, lista vazia", () => {
        const soDegrau = resolverBeneficios(degrauOuro, null);
        expect(soDegrau.every((b) => b.fonte === "degrau")).toBe(true);
        expect(resolverBeneficios(null, null)).toEqual([]);
    });

    it("basta um dos dois querer avisar o cliente da subida", () => {
        const resolvido = resolverBeneficios(BENEFICIOS_VAZIOS, { ...BENEFICIOS_VAZIOS, avisarSubida: true });
        expect(resolvido.find((b) => b.chave === "avisarSubida")).toMatchObject({ valor: true, fonte: "vip" });
    });

    it("usa os rótulos recebidos, para a tela não mostrar a chave crua", () => {
        const resolvido = resolverBeneficios({ ...BENEFICIOS_VAZIOS, descontoPercentual: 5 }, null, { descontoPercentual: "Desconto automático" });
        expect(resolvido[0].rotulo).toBe("Desconto automático");
    });
});

describe("módulo desligado e chaves de cache", () => {
    it("reconhece o 409 niveis_desligado e só ele", () => {
        expect(moduloDesligado(new ApiError(409, "Módulo desligado", { code: "niveis_desligado" }))).toBe(true);
        expect(moduloDesligado(new ApiError(403, "Sem permissão", { code: "sem_permissao" }))).toBe(false);
        expect(moduloDesligado(new Error("qualquer coisa"))).toBe(false);
        expect(moduloDesligado(null)).toBe(false);
    });

    it('toda chave começa em ["niveis", tenantId] (CONTEXTO §5.2)', () => {
        const t = "11111111-1111-1111-1111-111111111111";
        expect(niveisKeys.todos(t)).toEqual(["niveis", t]);
        expect(niveisKeys.clienteConfig(t)).toEqual(["niveis", t, "cliente", "config"]);
        expect(niveisKeys.equipeConfig(t)).toEqual(["niveis", t, "equipe", "config"]);
        expect(niveisKeys.equipePendentes(t)).toEqual(["niveis", t, "equipe", "pendentes"]);
        expect(niveisKeys.cliente(t, "c1")).toEqual(["niveis", t, "cliente", "ficha", "c1"]);
        expect(niveisKeys.equipePessoa(t, "u1")).toEqual(["niveis", t, "equipe", "pessoa", "u1"]);

        // Sem tenant a chave é ["niveis", null] e não ["niveis", undefined]: `undefined` no array de
        // chave faz o TanStack Query tratar duas consultas diferentes como a mesma.
        expect(niveisKeys.todos(undefined)).toEqual(["niveis", null]);
        expect(niveisKeys.clienteConfig(null)).toEqual(["niveis", null, "cliente", "config"]);
    });

    it("a ficha de um cliente NUNCA colide com a régua, nem com um id esquisito", () => {
        const t = "t1";
        // Sem o "ficha" no meio, um cliente de id "config" teria a chave da régua e a ficha dele
        // apareceria no lugar da configuração da oficina — sem erro em lugar nenhum.
        expect(niveisKeys.cliente(t, "config")).not.toEqual(niveisKeys.clienteConfig(t));
        expect(niveisKeys.equipePessoa(t, "pendentes")).not.toEqual(niveisKeys.equipePendentes(t));
    });
});
