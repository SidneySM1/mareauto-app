// Gráficos dos relatórios (TELAS §3.24), em recharts.
//
// FORMA ESCOLHIDA PELO TRABALHO DO DADO, não por gosto:
//   · faturamento no tempo e sua COMPOSIÇÃO → barra empilhada vertical;
//   · OS por status, tempo por etapa, funil do Radar, formas de pagamento → barra HORIZONTAL
//     (rótulos longos em português não caber num eixo X é o defeito mais comum destes cartões);
//   · taxa de aprovação, ticket, NPS → número grande, não gráfico (dois números não viram pizza);
//   · produtividade por mecânico e top de catálogo → TABELA (muitas medidas por entidade).
//
// REGRAS APLICADAS (skill de dataviz):
//   · um eixo só — nunca dois eixos Y;
//   · marcas finas, ponta de 4 px arredondada e vão de 2 px entre segmentos empilhados;
//   · grade e eixos recessivos (tokens de texto, nunca a cor da série);
//   · legenda sempre presente com 2+ séries; série única não leva legenda (o título já a nomeia);
//   · tooltip de hover em toda forma (gráfico em HTML É interativo);
//   · cor segue a ENTIDADE, nunca a posição no ranking.
import type { ReactNode } from "react";
import { Bar, BarChart, CartesianGrid, Cell, Legend, ResponsiveContainer, Tooltip, XAxis, YAxis } from "recharts";
import { COR_DE_SERIE_UNICA, SERIES_DE_FATURAMENTO } from "@/lib/labels/relatorios";
import type { PontoDeFaturamento } from "@/lib/api/relatorios";
import { formatMoney } from "@/utils/money";
import { cx } from "@/utils/cx";

/** Altura padrão de um gráfico de cartão. Em 390 px é o que cabe sem empurrar o resto da tela. */
const ALTURA = 240;

/** Vão de 2 px entre segmentos empilhados, feito com a cor da superfície (skill de dataviz). */
const VAO_ENTRE_SEGMENTOS = 2;

const EIXO = { fontSize: 11, fill: "var(--color-text-tertiary)" } as const;
const GRADE = "var(--color-border-secondary)";

/**
 * Tooltip com tokens de TEXTO (e não com a cor da série no texto): a cor identifica a marca ao
 * lado, nunca o número. Formatação em pt-BR vem de `utils/money`.
 */
function TooltipDoGrafico({
    active,
    payload,
    label,
    formatar,
}: {
    active?: boolean;
    payload?: { name?: string; value?: number | string; color?: string; dataKey?: string | number }[];
    label?: string | number;
    formatar?: (valor: number) => string;
}) {
    if (!active || !payload?.length) return null;
    const formato = formatar ?? ((v: number) => formatMoney(v));

    return (
        <div className="rounded-lg bg-primary px-3 py-2 text-xs shadow-lg ring-1 ring-secondary">
            {label !== undefined && <p className="mb-1 font-semibold text-primary">{label}</p>}
            <ul className="flex flex-col gap-0.5">
                {payload.map((p) => (
                    <li key={String(p.dataKey ?? p.name)} className="flex items-center gap-2">
                        <span className="size-2 shrink-0 rounded-full" style={{ backgroundColor: p.color }} aria-hidden="true" />
                        <span className="text-tertiary">{p.name}</span>
                        <span className="ml-auto font-medium text-primary tabular-nums">
                            {formato(typeof p.value === "number" ? p.value : Number(p.value ?? 0))}
                        </span>
                    </li>
                ))}
            </ul>
        </div>
    );
}

/** Legenda em tokens de texto, com a bolinha da série. Sempre presente com 2+ séries. */
function LegendaDoGrafico({ series }: { series: readonly { chave: string; rotulo: string; cor: string }[] }) {
    return (
        <ul className="flex flex-wrap items-center gap-x-4 gap-y-1 px-1 pt-2">
            {series.map((s) => (
                <li key={s.chave} className="flex items-center gap-1.5 text-xs text-tertiary">
                    <span className="size-2 rounded-full" style={{ backgroundColor: s.cor }} aria-hidden="true" />
                    {s.rotulo}
                </li>
            ))}
        </ul>
    );
}

export interface FaturamentoChartProps {
    baldes: PontoDeFaturamento[];
    className?: string;
}

/**
 * Faturamento por período: barra EMPILHADA (mão de obra + peças + terceiros + taxas).
 * Empilhada e não agrupada porque a pergunta do dono é "quanto entrou e de quê" — o total tem de
 * ser legível de relance, e quatro barras lado a lado por dia viram serrote.
 */
export function FaturamentoChart({ baldes, className }: FaturamentoChartProps) {
    return (
        <figure className={cx("flex flex-col", className)}>
            <div style={{ height: ALTURA }}>
                <ResponsiveContainer width="100%" height="100%">
                    <BarChart data={baldes as PontoDeFaturamento[]} margin={{ top: 4, right: 4, bottom: 0, left: 4 }} barCategoryGap="20%">
                        {/* Grade só na horizontal: a vertical não ajuda a ler valor e polui. */}
                        <CartesianGrid stroke={GRADE} strokeDasharray="3 3" vertical={false} />
                        <XAxis dataKey="rotulo" tick={EIXO} stroke={GRADE} tickLine={false} interval="preserveStartEnd" />
                        <YAxis
                            tick={EIXO}
                            stroke={GRADE}
                            tickLine={false}
                            axisLine={false}
                            width={64}
                            tickFormatter={(v: number) => formatMoney(v, { empty: "0" }).replace("R$ ", "")}
                        />
                        <Tooltip content={<TooltipDoGrafico />} cursor={{ fill: "var(--color-bg-secondary)" }} />
                        <Legend content={() => <LegendaDoGrafico series={SERIES_DE_FATURAMENTO} />} />
                        {SERIES_DE_FATURAMENTO.map((serie, i) => (
                            <Bar
                                key={serie.chave}
                                dataKey={serie.chave}
                                name={serie.rotulo}
                                stackId="faturamento"
                                fill={serie.cor}
                                // Vão de 2 px na cor da superfície entre segmentos, e ponta de 4 px
                                // só no último da pilha (a ponta pertence ao topo, não a cada fatia).
                                stroke="var(--color-bg-primary)"
                                strokeWidth={VAO_ENTRE_SEGMENTOS}
                                radius={i === SERIES_DE_FATURAMENTO.length - 1 ? [4, 4, 0, 0] : 0}
                                maxBarSize={48}
                            />
                        ))}
                    </BarChart>
                </ResponsiveContainer>
            </div>
        </figure>
    );
}

export interface BarrasHorizontaisProps {
    dados: { chave: string; rotulo: string; valor: number }[];
    /** Formatação do valor (dinheiro, horas, contagem). */
    formatar?: (valor: number) => string;
    /** Cor por item quando a identidade importa (status da OS); sem isto, série única. */
    cores?: Record<string, string>;
    /** Largura da coluna de rótulos: "Orçamento enviado" precisa de mais que "Pronto". */
    larguraDoRotulo?: number;
    altura?: number;
    className?: string;
}

/**
 * Barras horizontais para rótulo longo (status da OS, etapa, forma de pagamento, funil).
 * Série ÚNICA não leva legenda: o título do cartão já diz o que é (skill de dataviz).
 */
export function BarrasHorizontais({ dados, formatar, cores, larguraDoRotulo = 120, altura, className }: BarrasHorizontaisProps) {
    const formato = formatar ?? ((v: number) => String(v));
    // 36 px por linha: o alvo de toque do tooltip no celular e um gráfico que não vira listra.
    const alturaFinal = altura ?? Math.max(120, dados.length * 36 + 16);

    return (
        <figure className={cx("flex flex-col", className)}>
            <div style={{ height: alturaFinal }}>
                <ResponsiveContainer width="100%" height="100%">
                    <BarChart data={dados} layout="vertical" margin={{ top: 0, right: 48, bottom: 0, left: 0 }} barCategoryGap="25%">
                        <CartesianGrid stroke={GRADE} strokeDasharray="3 3" horizontal={false} />
                        <XAxis type="number" tick={EIXO} stroke={GRADE} tickLine={false} axisLine={false} tickFormatter={formato} />
                        <YAxis
                            type="category"
                            dataKey="rotulo"
                            tick={EIXO}
                            stroke={GRADE}
                            tickLine={false}
                            axisLine={false}
                            width={larguraDoRotulo}
                        />
                        <Tooltip content={<TooltipDoGrafico formatar={formato} />} cursor={{ fill: "var(--color-bg-secondary)" }} />
                        <Bar dataKey="valor" name="Total" radius={[0, 4, 4, 0]} maxBarSize={24} fill={COR_DE_SERIE_UNICA}>
                            {cores &&
                                dados.map((d) => (
                                    // Cor pela ENTIDADE (a chave), nunca pela posição: filtrar a
                                    // lista não pode repintar quem sobrou.
                                    <Cell key={d.chave} fill={cores[d.chave] ?? COR_DE_SERIE_UNICA} />
                                ))}
                        </Bar>
                    </BarChart>
                </ResponsiveContainer>
            </div>
        </figure>
    );
}

/**
 * Tabela simples de relatório (produtividade, top de catálogo, estoque): sem gráfico, porque são
 * muitas medidas por entidade. Também é a "visão de tabela" que a skill de dataviz exige quando o
 * contraste da série fica abaixo de 3:1.
 */
export function TabelaDeRelatorio({
    colunas,
    linhas,
    className,
}: {
    colunas: { chave: string; rotulo: string; alinharADireita?: boolean }[];
    linhas: { chave: string; celulas: ReactNode[] }[];
    className?: string;
}) {
    return (
        <div className={cx("overflow-x-auto", className)}>
            <table className="w-full min-w-md text-sm">
                <thead>
                    <tr className="border-b border-secondary">
                        {colunas.map((c) => (
                            <th
                                key={c.chave}
                                scope="col"
                                className={cx("py-2 pr-3 text-xs font-medium text-tertiary", c.alinharADireita ? "text-right" : "text-left")}
                            >
                                {c.rotulo}
                            </th>
                        ))}
                    </tr>
                </thead>
                <tbody>
                    {linhas.map((linha) => (
                        // `key` é a identidade da linha (id do mecânico, do item), nunca o índice:
                        // estas listas reordenam por ranking a cada atualização.
                        <tr key={linha.chave} className="border-b border-secondary last:border-0">
                            {linha.celulas.map((celula, i) => (
                                <td
                                    key={colunas[i]?.chave ?? i}
                                    className={cx(
                                        "py-2 pr-3 text-secondary",
                                        colunas[i]?.alinharADireita && "text-right tabular-nums",
                                    )}
                                >
                                    {celula}
                                </td>
                            ))}
                        </tr>
                    ))}
                </tbody>
            </table>
        </div>
    );
}
