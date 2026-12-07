// Os rótulos e as contas de período dos Relatórios. Dois riscos reais aqui:
//
//   1. O PERÍODO EM UTC. `toISOString()` converte para UTC e, às 21h no Brasil, devolveria o dia
//      seguinte — o relatório viria com um dia de diferença e ninguém suspeitaria do fuso. A conta
//      usa os componentes LOCAIS da data, e este teste trava isso (o `vitest.global-setup.ts` fixa
//      o fuso em America/Sao_Paulo, então a asserção é determinística).
//
//   2. `null` virando zero. "—" é "não sei" (módulo desligado, sem avaliação); "0" é um fato. Uma
//      função que devolvesse "0" no lugar de "—" poria número falso na tela mais vista do sistema.
import { describe, expect, it } from "vitest";
import {
    CARTOES_DE_RELATORIO,
    CORES_DO_GRAFICO,
    ICONE_DE_ATENCAO,
    PERIODOS_DE_RELATORIO,
    PERIODO_PADRAO,
    SERIES_DE_FATURAMENTO,
    agrupamentoSugerido,
    diaCurtoDeRelatorio,
    horasDeRelatorio,
    iconeDeAtencao,
    nomeDoRelatorio,
    npsDeRelatorio,
    numeroDeRelatorio,
    percentualDeRelatorio,
    periodoDeRelatorioParaDatas,
} from "./relatorios";

describe("período", () => {
    it("7 dias inclui hoje e volta seis dias", () => {
        const { de, ate } = periodoDeRelatorioParaDatas("7", new Date(2026, 11, 7, 21, 30));

        expect(ate).toBe("2026-12-07");
        expect(de).toBe("2026-12-01");
    });

    it("usa o dia LOCAL mesmo às 21h (o erro clássico do toISOString)", () => {
        // 07/12 às 21:30 em São Paulo já é 08/12 em UTC. O relatório é do dia 07.
        const { ate } = periodoDeRelatorioParaDatas("30", new Date(2026, 11, 7, 21, 30));

        expect(ate).toBe("2026-12-07");
    });

    it("12 meses cobre 365 dias", () => {
        const { de, ate } = periodoDeRelatorioParaDatas("365", new Date(2026, 11, 7, 10, 0));

        expect(ate).toBe("2026-12-07");
        expect(de).toBe("2025-12-08");
    });

    it("período desconhecido cai nos 30 dias", () => {
        const { de, ate } = periodoDeRelatorioParaDatas("999" as never, new Date(2026, 11, 7, 10, 0));

        expect(ate).toBe("2026-12-07");
        expect(de).toBe("2026-11-08");
    });

    it("cada período sugere o agrupamento que não vira serrote", () => {
        expect(agrupamentoSugerido("7")).toBe("dia");
        expect(agrupamentoSugerido("30")).toBe("dia");
        expect(agrupamentoSugerido("90")).toBe("semana");
        expect(agrupamentoSugerido("365")).toBe("mes");
    });

    it("o padrão é um dos períodos declarados", () => {
        expect(PERIODOS_DE_RELATORIO.some((p) => p.id === PERIODO_PADRAO)).toBe(true);
    });
});

describe("formatação", () => {
    it("null é travessão, zero é zero", () => {
        expect(horasDeRelatorio(null)).toBe("—");
        expect(horasDeRelatorio(0)).toBe("0 h");
        expect(horasDeRelatorio(12.5)).toBe("12,5 h");

        expect(percentualDeRelatorio(null)).toBe("—");
        expect(percentualDeRelatorio(0)).toBe("0%");
        expect(percentualDeRelatorio(66.7)).toBe("66,7%");

        expect(numeroDeRelatorio(null)).toBe("—");
        expect(numeroDeRelatorio(0)).toBe("0");
        expect(numeroDeRelatorio(1234)).toBe("1.234");
    });

    it("NPS sem resposta é travessão — NPS 0 é um resultado ruim de verdade", () => {
        expect(npsDeRelatorio(null)).toBe("—");
        expect(npsDeRelatorio(0)).toBe("0");
        expect(npsDeRelatorio(-30)).toBe("-30");
        expect(npsDeRelatorio(100)).toBe("100");
    });

    it("dia curto não passa por Date (não muda de fuso)", () => {
        expect(diaCurtoDeRelatorio("2026-12-07")).toBe("07/12");
        expect(diaCurtoDeRelatorio("semana de 01/12")).toBe("semana de 01/12");
    });
});

describe("cartões e ícones", () => {
    it("os nove cartões de TELAS §3.24 estão declarados, cada um com nome e ícone", () => {
        expect(CARTOES_DE_RELATORIO).toHaveLength(9);
        expect(CARTOES_DE_RELATORIO.map((c) => c.chave)).toEqual([
            "faturamento",
            "os",
            "mecanicos",
            "clientes",
            "catalogo",
            "radar",
            "financeiro",
            "estoque",
            "resumos",
        ]);
        for (const cartao of CARTOES_DE_RELATORIO) {
            expect(cartao.nome.length).toBeGreaterThan(0);
            expect(cartao.descricao.length).toBeGreaterThan(0);
            expect(cartao.icone).toBeTruthy();
        }
    });

    it("nomeDoRelatorio cai na própria chave quando não conhece", () => {
        expect(nomeDoRelatorio("radar")).toBe("Funil do Radar");
        expect(nomeDoRelatorio("inventado")).toBe("inventado");
    });

    it("todo tipo de atenção do servidor tem ícone, e o desconhecido cai no padrão", () => {
        const tipos = [
            "overdue",
            "due_today",
            "quotes_waiting",
            "part_requests_open",
            "ready_not_collected",
            "stale_os",
            "messages_failed",
            "low_scores",
            "receivables_overdue",
            "below_minimum",
        ];
        for (const tipo of tipos) expect(ICONE_DE_ATENCAO[tipo]).toBeTruthy();
        // Tipo novo no servidor não pode virar `undefined` no `<Icone />` (isso derruba o render).
        expect(iconeDeAtencao("tipo_que_ainda_nao_existe")).toBeTruthy();
    });
});

describe("paleta dos gráficos", () => {
    it("usa tokens do tema, nunca hex — senão o gráfico fica ilegível no modo escuro", () => {
        for (const cor of Object.values(CORES_DO_GRAFICO)) {
            expect(cor).toMatch(/^var\(--color-utility-/);
        }
    });

    it("as séries de faturamento têm ordem fixa e cores distintas", () => {
        expect(SERIES_DE_FATURAMENTO.map((s) => s.chave)).toEqual(["maoDeObra", "pecas", "terceiros", "taxas"]);
        const cores = new Set(SERIES_DE_FATURAMENTO.map((s) => s.cor));
        expect(cores.size).toBe(SERIES_DE_FATURAMENTO.length);
    });
});
