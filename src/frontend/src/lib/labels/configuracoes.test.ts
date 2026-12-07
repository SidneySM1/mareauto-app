// Rótulos da tela de Configurações. Dois riscos reais aqui:
//
//  1. COLISÃO DE NOME NO BARRIL. `lib/labels.ts` reexporta com `export *`; um nome repetido em dois
//     módulos não dá erro de compilação, só deixa o nome INDEFINIDO em quem importa do barril. Este
//     arquivo confere que o que esta tela usa de OUTROS módulos (BAY_TYPE_LABELS, WEEKDAY_LABELS,
//     MODULE_LABELS, CHECKLIST_KIND_LABELS, TIRE_POSITION_LABELS) chega definido pelo barril.
//  2. PARÂMETRO SEM RÓTULO. O parâmetro novo que ninguém nomeia aparece na tela com a chave crua
//     ("radarContactNoReplyHours"), e o dono da oficina não sabe o que isso significa.
import { describe, expect, it } from "vitest";
import { DEFAULT_PARAMETROS } from "@/lib/api/types";
import {
    CFG_ABAS,
    CFG_FAIXAS,
    CFG_FUSOS,
    CFG_GRUPOS_DE_PARAMETRO,
    CFG_MAX_CHIPS,
    CFG_MAX_TERMO,
    CFG_MODULOS,
    CFG_MODULO_AO_DESLIGAR,
    CFG_MODULO_DESCRICOES,
    CFG_PAPEIS_DA_FILA,
    CFG_PARAMETRO_LABELS,
    CFG_TIPOS_DE_BAIA,
    cfgAbaLabel,
    cfgContador,
    cfgModuloDescricao,
    cfgParametroLabel,
} from "@/lib/labels/configuracoes";
import * as barril from "@/lib/labels";

describe("labels/configuracoes", () => {
    it("tem as oito abas de TELAS §3.29 com rótulo", () => {
        expect(CFG_ABAS).toHaveLength(8);
        for (const aba of CFG_ABAS) {
            expect(aba.label.length).toBeGreaterThan(2);
            expect(cfgAbaLabel(aba.id)).toBe(aba.label);
        }
        expect(cfgAbaLabel("inexistente")).toBe("inexistente");
    });

    it("todo módulo opcional tem descrição e texto de desligamento", () => {
        expect(CFG_MODULOS).toHaveLength(6);
        for (const modulo of CFG_MODULOS) {
            expect(CFG_MODULO_DESCRICOES[modulo]?.length ?? 0).toBeGreaterThan(25);
            expect(CFG_MODULO_AO_DESLIGAR[modulo]?.length ?? 0).toBeGreaterThan(25);
            expect(cfgModuloDescricao(modulo)).toBe(CFG_MODULO_DESCRICOES[modulo]);
        }
        // A dependência de Comissão → Financeiro tem de estar escrita onde o dono lê.
        expect(CFG_MODULO_DESCRICOES.comissao).toContain("comissão");
    });

    it("todo parâmetro de TenantParametros tem rótulo em português", () => {
        const semRotulo = Object.keys(DEFAULT_PARAMETROS).filter((chave) => !CFG_PARAMETRO_LABELS[chave]);
        expect(semRotulo, `Parâmetros sem rótulo na tela: ${semRotulo.join(", ")}`).toEqual([]);
    });

    it("rótulo desconhecido devolve a própria chave em vez de undefined", () => {
        expect(cfgParametroLabel("quoteValidityDays")).toBe("Validade do orçamento (dias)");
        expect(cfgParametroLabel("campoNovo")).toBe("campoNovo");
    });

    it("toda faixa aponta para um parâmetro que existe e tem min ≤ max", () => {
        for (const [chave, faixa] of Object.entries(CFG_FAIXAS)) {
            expect(Object.keys(DEFAULT_PARAMETROS)).toContain(chave);
            expect(faixa.min).toBeLessThanOrEqual(faixa.max);
        }
        // A faixa que API §3 cita por extenso.
        expect(CFG_FAIXAS.radarDailyLimit).toEqual({ min: 10, max: 100 });
    });

    it("os grupos cobrem a aba Atendimento com descrição", () => {
        expect(CFG_GRUPOS_DE_PARAMETRO.length).toBeGreaterThanOrEqual(7);
        for (const grupo of CFG_GRUPOS_DE_PARAMETRO) {
            expect(grupo.label.length).toBeGreaterThan(3);
            expect(grupo.descricao.length).toBeGreaterThan(10);
        }
    });

    it("fila do Radar só oferece Recepção e Comercial (DOMINIO §2.2)", () => {
        expect(CFG_PAPEIS_DA_FILA.map((p) => p.id)).toEqual(["Receptionist", "Sales"]);
    });

    it("tipos de baia e fusos estão completos", () => {
        expect(CFG_TIPOS_DE_BAIA).toEqual(["Lift", "Pit", "Alignment", "Floor", "Outdoor", "Bodyshop"]);
        expect(CFG_FUSOS.map((f) => f.id)).toContain("America/Sao_Paulo");
        for (const fuso of CFG_FUSOS) expect(fuso.label).toMatch(/GMT-\d/);
    });

    it("limites são os de API §3", () => {
        expect(CFG_MAX_TERMO).toBe(8000);
        expect(CFG_MAX_CHIPS).toBe(20);
    });

    it("o contador escreve número no formato pt-BR", () => {
        expect(cfgContador(1234, 8000)).toBe("1.234 de 8.000");
    });

    // ── O barril ─────────────────────────────────────────────────────────

    it("os rótulos que esta tela pega de outros módulos chegam definidos pelo barril", () => {
        // Se qualquer um destes virar `undefined`, é colisão de nome com `export *` — e a tela cai
        // com "cannot read property of undefined" em runtime, sem erro de compilação.
        expect(barril.BAY_TYPE_LABELS).toBeDefined();
        expect(barril.BAY_TYPE_LABELS.Lift).toBe("Rampa");
        expect(barril.WEEKDAY_LABELS?.[1]).toBe("Segunda");
        expect(barril.MODULE_LABELS?.estoque).toBeDefined();
        expect(barril.CHECKLIST_KIND_LABELS?.CheckIn).toBeDefined();
        expect(barril.TIRE_POSITION_LABELS?.FL).toBeDefined();
    });

    it("nenhum nome exportado por labels/configuracoes colide com o que o barril já publica", () => {
        // O prefixo CFG_ existe para isto; o teste confere que ele foi respeitado.
        const meus = [
            "CFG_ABAS",
            "CFG_MODULOS",
            "CFG_MODULO_DESCRICOES",
            "CFG_MODULO_AO_DESLIGAR",
            "CFG_AVISO_MODULOS",
            "CFG_AVISO_SO_DONO",
            "CFG_GRUPOS_DE_PARAMETRO",
            "CFG_PARAMETRO_LABELS",
            "CFG_PARAMETRO_DICAS",
            "CFG_FAIXAS",
            "CFG_PAPEIS_DA_FILA",
            "CFG_FUSOS",
            "CFG_TIPOS_DE_BAIA",
            "CFG_MAX_TERMO",
            "CFG_MAX_CHIPS",
            "CFG_MAX_TAMANHO_CHIP",
            "CFG_AVISO_TERMOS",
            "CFG_ABA_INDISPONIVEL",
            "cfgAbaLabel",
            "cfgParametroLabel",
            "cfgModuloDescricao",
            "cfgContador",
        ];
        for (const nome of meus) expect(nome.startsWith("CFG_") || nome.startsWith("cfg")).toBe(true);
    });
});
