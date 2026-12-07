import { describe, expect, it } from "vitest";
import type { BuscaAcao, BuscaGrupo, BuscaTipoDetectado } from "@/lib/api/busca";
import {
    BUSCA_ACAO_DESCRICOES,
    BUSCA_DICA,
    BUSCA_GRUPO_LABELS,
    BUSCA_MAX_RECENTES,
    BUSCA_MIN_CARACTERES,
    BUSCA_ORDEM_DOS_GRUPOS,
    BUSCA_TIPO_LABELS,
    acaoDeBuscaLabel,
    buscaGrupoLabel,
    buscaTipoLabel,
    dataDeBusca,
    ordemDosGruposDeBusca,
    osDeBuscaDescricao,
    ultimaVisitaDeBusca,
    veiculoDeBuscaDescricao,
    veiculosDeBuscaLabel,
} from "@/lib/labels/busca";

// Os quatro tipos de API §22, literais de propósito: se o backend ganhar um quinto, o teste quebra e
// alguém escreve o rótulo em português — em vez de a paleta mostrar a chave crua no balcão.
const TIPOS: BuscaTipoDetectado[] = ["placa", "telefone", "numero", "texto"];
const GRUPOS: BuscaGrupo[] = ["acoes", "os", "veiculos", "clientes"];

describe("rótulos da busca", () => {
    it("tem rótulo em pt-BR para os quatro tipos detectados", () => {
        for (const tipo of TIPOS) {
            expect(BUSCA_TIPO_LABELS[tipo]).toBeTruthy();
            expect(buscaTipoLabel(tipo)).toBe(BUSCA_TIPO_LABELS[tipo]);
        }
        expect(Object.keys(BUSCA_TIPO_LABELS).sort()).toEqual([...TIPOS].sort());
    });

    it("tem título em pt-BR para os quatro grupos", () => {
        for (const grupo of GRUPOS) expect(buscaGrupoLabel(grupo)).toBeTruthy();
        expect(BUSCA_GRUPO_LABELS.os).toBe("Ordens de serviço");
        expect(BUSCA_GRUPO_LABELS.veiculos).toBe("Veículos");
        expect(BUSCA_GRUPO_LABELS.clientes).toBe("Clientes");
    });

    it("tipo desconhecido do backend não deixa a tela em branco", () => {
        expect(buscaTipoLabel("sei_la" as BuscaTipoDetectado)).toBe(BUSCA_TIPO_LABELS.texto);
    });

    it("usa as constantes de TELAS §2: 2 caracteres e 5 recentes", () => {
        expect(BUSCA_MIN_CARACTERES).toBe(2);
        expect(BUSCA_MAX_RECENTES).toBe(5);
        expect(BUSCA_DICA).toContain("placa");
    });
});

describe("ordem dos grupos", () => {
    it("placa mostra veículos primeiro; telefone, clientes; número, OS (BUS-01)", () => {
        expect(ordemDosGruposDeBusca("placa")[0]).toBe("veiculos");
        expect(ordemDosGruposDeBusca("telefone")[0]).toBe("clientes");
        expect(ordemDosGruposDeBusca("numero")[0]).toBe("os");
        expect(ordemDosGruposDeBusca("texto")[0]).toBe("os");
    });

    it("cada tipo lista os TRÊS grupos, sem repetir e sem incluir `acoes`", () => {
        for (const tipo of TIPOS) {
            const ordem = ordemDosGruposDeBusca(tipo);
            expect(ordem).toHaveLength(3);
            expect(new Set(ordem).size).toBe(3);
            expect(ordem).not.toContain("acoes");
        }
        expect(Object.keys(BUSCA_ORDEM_DOS_GRUPOS).sort()).toEqual([...TIPOS].sort());
    });

    it("tipo desconhecido cai na ordem de texto", () => {
        expect(ordemDosGruposDeBusca("qualquer" as BuscaTipoDetectado)).toEqual(BUSCA_ORDEM_DOS_GRUPOS.texto);
    });
});

describe("ação sugerida", () => {
    const acao = (extra: Partial<BuscaAcao> = {}): BuscaAcao => ({
        tipo: "nova_entrada",
        placa: "ABC1D23",
        placaFormatada: "ABC-1D23",
        rotulo: "Nova entrada com a placa ABC-1D23",
        ...extra,
    });

    it("usa o rótulo que o backend mandou", () => {
        expect(acaoDeBuscaLabel(acao())).toBe("Nova entrada com a placa ABC-1D23");
    });

    it("monta o texto quando o backend não manda rótulo", () => {
        expect(acaoDeBuscaLabel(acao({ rotulo: "" }))).toBe("Nova entrada com a placa ABC-1D23");
        expect(acaoDeBuscaLabel(acao({ rotulo: "", placaFormatada: null }))).toBe("Nova entrada");
    });

    it("ação desconhecida não quebra a paleta", () => {
        expect(acaoDeBuscaLabel(acao({ tipo: "coisa_nova", rotulo: "" }))).toBe("coisa_nova");
    });

    it("explica em uma linha por que a ação apareceu", () => {
        expect(BUSCA_ACAO_DESCRICOES.nova_entrada).toContain("não está cadastrada");
    });
});

describe("textos de apoio", () => {
    it("formata a data e aceita vazio", () => {
        expect(dataDeBusca("2026-06-01T12:00:00Z")).toBe("01/06/2026");
        expect(dataDeBusca(null)).toBe("—");
        expect(dataDeBusca("nada disso")).toBe("—");
    });

    it("diz quando o cliente nunca passou pela oficina", () => {
        expect(ultimaVisitaDeBusca("2026-06-01T12:00:00Z")).toBe("Última visita em 01/06/2026");
        expect(ultimaVisitaDeBusca(null)).toBe("Nunca passou pela oficina");
    });

    it("conta veículos no singular e no plural", () => {
        expect(veiculosDeBuscaLabel(0)).toBe("Sem veículo");
        expect(veiculosDeBuscaLabel(1)).toBe("1 veículo");
        expect(veiculosDeBuscaLabel(3)).toBe("3 veículos");
    });

    it("descreve o veículo com o que existir", () => {
        expect(veiculoDeBuscaDescricao("Civic", 2008, "Sidney Mota")).toBe("Civic 2008 · Sidney Mota");
        expect(veiculoDeBuscaDescricao("Civic", null, "Sidney Mota")).toBe("Civic · Sidney Mota");
        expect(veiculoDeBuscaDescricao("Civic", 2008, null)).toBe("Civic 2008");
    });

    it("descreve a OS com status e cliente", () => {
        expect(osDeBuscaDescricao("Em execução", "Sidney Mota")).toBe("Em execução · Sidney Mota");
        expect(osDeBuscaDescricao("Em execução", null)).toBe("Em execução");
    });
});
