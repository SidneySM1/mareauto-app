// Rótulos, ícones e cores do Início e dos Relatórios, espelhando `API/Common/Rotulos.Relatorios.cs`.
// O INTEGRADOR re-exporta este arquivo em `src/lib/labels.ts` (barril).
//
// Os nomes levam sufixo (`_DE_ATENCAO`, `_DE_RELATORIO`, `DO_INICIO`) de propósito: `labels.ts` usa
// `export *`, e nome repetido entre dois módulos não dá erro de compilação — só deixa o nome
// INDEFINIDO em quem importa do barril. Conferido antes de nomear.
import type { FC } from "react";
import {
    AlertTriangle,
    BankNote01,
    BarChart01,
    Car01,
    ClipboardCheck,
    Clock,
    CurrencyDollarCircle,
    FileX02,
    MessageXCircle,
    Package,
    Star01,
    Tag01,
    Target04,
    Tool02,
    Users01,
} from "@untitledui/icons";
import type { NotificationSeverity } from "@/lib/api/types";

// ── "Precisa de atenção" (TELAS §3.2) ──────────────────────────────────────

/** Ícone de cada tipo de item. A chave é a do servidor (inglês), o ícone é escolha de tela. */
export const ICONE_DE_ATENCAO: Record<string, FC<{ className?: string }>> = {
    overdue: AlertTriangle,
    due_today: Clock,
    quotes_waiting: FileX02,
    part_requests_open: Package,
    ready_not_collected: Car01,
    stale_os: Clock,
    messages_failed: MessageXCircle,
    low_scores: Star01,
    receivables_overdue: CurrencyDollarCircle,
    below_minimum: Package,
};

/** Fallback quando o servidor trouxer um tipo que esta versão da tela não conhece. */
export const ICONE_DE_ATENCAO_PADRAO = AlertTriangle;

export function iconeDeAtencao(tipo: string): FC<{ className?: string }> {
    return ICONE_DE_ATENCAO[tipo] ?? ICONE_DE_ATENCAO_PADRAO;
}

/** Cor do chip/ícone por severidade — mesmas cores semânticas do resto do sistema. */
export const COR_DA_SEVERIDADE: Record<NotificationSeverity, "error" | "warning" | "gray"> = {
    Critical: "error",
    Warning: "warning",
    Info: "gray",
};

/** Classe de texto por severidade (tokens semânticos; nunca `text-red-600`). */
export const TEXTO_DA_SEVERIDADE: Record<NotificationSeverity, string> = {
    Critical: "text-error-primary",
    Warning: "text-warning-primary",
    Info: "text-tertiary",
};

export const ORDEM_DA_SEVERIDADE: Record<NotificationSeverity, number> = {
    Critical: 0,
    Warning: 1,
    Info: 2,
};

// ── Checklist de boas-vindas (first-run) ───────────────────────────────────

export const ICONE_DE_BOAS_VINDAS: Record<string, FC<{ className?: string }>> = {
    oficina: Tool02,
    logo: Tool02,
    modulos: BarChart01,
    catalogo: Tag01,
    whatsapp: MessageXCircle,
    equipe: Users01,
    primeira_entrada: ClipboardCheck,
};

// ── Cartões de Relatórios (TELAS §3.24) ────────────────────────────────────

export interface CartaoDeRelatorio {
    chave: string;
    nome: string;
    descricao: string;
    icone: FC<{ className?: string }>;
}

/**
 * Os nove cartões, na ordem em que a tela os desenha. A tela só mostra os que
 * `GET /api/relatorios/disponiveis` autorizar — o Comercial vê um (Radar) e o Financeiro dois.
 */
export const CARTOES_DE_RELATORIO: CartaoDeRelatorio[] = [
    { chave: "faturamento", nome: "Faturamento", descricao: "Mão de obra, peças, terceiros e descontos", icone: BankNote01 },
    { chave: "os", nome: "Ordens de serviço", descricao: "Por status e origem, tempo por etapa e aprovação", icone: ClipboardCheck },
    { chave: "mecanicos", nome: "Produtividade", descricao: "Horas apontadas × vendidas, OS e retrabalho", icone: Tool02 },
    { chave: "clientes", nome: "Clientes", descricao: "Ticket médio, recorrência e quem não volta", icone: Users01 },
    { chave: "catalogo", nome: "Catálogo", descricao: "Top serviços e peças, e o que o cliente recusa", icone: Tag01 },
    { chave: "radar", nome: "Funil do Radar", descricao: "De sugestão gerada a carro entregue", icone: Target04 },
    { chave: "financeiro", nome: "Financeiro", descricao: "Recebimentos por forma, inadimplência e comissões", icone: CurrencyDollarCircle },
    { chave: "estoque", nome: "Estoque", descricao: "Abaixo do mínimo, parado e giro", icone: Package },
    { chave: "resumos", nome: "Resumos enviados", descricao: "Histórico do resumo diário e semanal", icone: BarChart01 },
];

export function nomeDoRelatorio(chave: string): string {
    return CARTOES_DE_RELATORIO.find((c) => c.chave === chave)?.nome ?? chave;
}

// ── Seletor de período ─────────────────────────────────────────────────────

/** Períodos do seletor de Relatórios (olham para trás; o DateChips da fundação olha para frente). */
export const PERIODOS_DE_RELATORIO = [
    { id: "7", label: "7 dias", dias: 7, agrupar: "dia" as const },
    { id: "30", label: "30 dias", dias: 30, agrupar: "dia" as const },
    { id: "90", label: "90 dias", dias: 90, agrupar: "semana" as const },
    { id: "365", label: "12 meses", dias: 365, agrupar: "mes" as const },
] as const;

export type PeriodoDeRelatorio = (typeof PERIODOS_DE_RELATORIO)[number]["id"];

export const PERIODO_PADRAO: PeriodoDeRelatorio = "30";

export const AGRUPAMENTOS_DE_RELATORIO = [
    { id: "dia", label: "Por dia" },
    { id: "semana", label: "Por semana" },
    { id: "mes", label: "Por mês" },
] as const;

const iso = (data: Date) => `${data.getFullYear()}-${String(data.getMonth() + 1).padStart(2, "0")}-${String(data.getDate()).padStart(2, "0")}`;

/**
 * Converte o chip de período nas datas `de`/`ate` que a API espera (`YYYY-MM-DD`, dia LOCAL).
 * `iso` monta a data pelos componentes locais de propósito: `toISOString()` converte para UTC e,
 * à noite no Brasil, devolveria o dia seguinte — o relatório viria com um dia de diferença.
 */
export function periodoDeRelatorioParaDatas(periodo: PeriodoDeRelatorio, hoje = new Date()): { de: string; ate: string } {
    const item = PERIODOS_DE_RELATORIO.find((p) => p.id === periodo) ?? PERIODOS_DE_RELATORIO[1];
    const inicio = new Date(hoje);
    inicio.setDate(inicio.getDate() - (item.dias - 1));
    return { de: iso(inicio), ate: iso(hoje) };
}

export function agrupamentoSugerido(periodo: PeriodoDeRelatorio): "dia" | "semana" | "mes" {
    return (PERIODOS_DE_RELATORIO.find((p) => p.id === periodo) ?? PERIODOS_DE_RELATORIO[1]).agrupar;
}

// ── Formatação ─────────────────────────────────────────────────────────────

const NUMERO = new Intl.NumberFormat("pt-BR", { maximumFractionDigits: 1 });
const INTEIRO = new Intl.NumberFormat("pt-BR", { maximumFractionDigits: 0 });

/** "12,5 h". `null` vira "—". */
export function horasDeRelatorio(valor: number | null | undefined): string {
    return valor === null || valor === undefined || Number.isNaN(valor) ? "—" : `${NUMERO.format(valor)} h`;
}

/** "67%". `null` vira "—". */
export function percentualDeRelatorio(valor: number | null | undefined): string {
    return valor === null || valor === undefined || Number.isNaN(valor) ? "—" : `${NUMERO.format(valor)}%`;
}

/** "1.234". `null` vira "—" — é a diferença entre "não entrou nada" e "não sei". */
export function numeroDeRelatorio(valor: number | null | undefined): string {
    return valor === null || valor === undefined || Number.isNaN(valor) ? "—" : INTEIRO.format(valor);
}

/** NPS de −100 a 100; sem resposta é "—", nunca 0 (NPS 0 é um resultado ruim de verdade). */
export function npsDeRelatorio(valor: number | null | undefined): string {
    return valor === null || valor === undefined ? "—" : INTEIRO.format(valor);
}

/** "07/12" a partir de `YYYY-MM-DD`, sem passar por `Date` (que mudaria o fuso). */
export function diaCurtoDeRelatorio(iso8601: string): string {
    const [, mes, dia] = iso8601.split("-");
    return mes && dia ? `${dia}/${mes}` : iso8601;
}

/**
 * Paleta categórica dos gráficos, em ORDEM FIXA e nunca ciclada.
 *
 * São VARIÁVEIS do tema, não hex: o recharts aceita a cor como string e `var(--token)` resolve
 * dentro do SVG, então o gráfico troca sozinho no modo escuro — hex fixo ficaria ilegível no escuro,
 * que é o que TELAS §0 proíbe.
 *
 * POR QUE O PASSO 400 DE CADA RAMPA: `theme.css` inverte 400↔600 no escuro, então
 * `utility-X-400` vale o passo 400 no claro e o 600 no escuro — e é o único par de passos que fica
 * dentro da faixa de luminosidade nos DOIS modos. Validado com o script da skill de dataviz:
 *   claro  (#60a5fa, #fb923c, #818cf8, #f472b6): faixa, croma, separação CVD e visão normal PASSAM;
 *   escuro (#2563eb, #ea580c, #4f46e5, #db2777): idem.
 * O único aviso nos dois modos é contraste < 3:1 contra a superfície, e ele é compensado como a
 * própria skill exige: legenda sempre presente, totais rotulados ao lado do gráfico e tabela/CSV
 * com os mesmos números.
 *
 * Desconto NÃO é uma quinta cor: é redução, aparece como indicador numérico ao lado do gráfico.
 * Cor de série nunca é cor de status (sucesso/erro são reservadas).
 */
export const CORES_DO_GRAFICO = {
    maoDeObra: "var(--color-utility-blue-400)",
    pecas: "var(--color-utility-orange-400)",
    terceiros: "var(--color-utility-indigo-400)",
    taxas: "var(--color-utility-pink-400)",
} as const;

/** Série única (funil, tempo por etapa, formas de pagamento): a cor da marca, sem legenda. */
export const COR_DE_SERIE_UNICA = "var(--color-utility-blue-400)";

/** Ordem fixa das séries de faturamento — o 1º nome sempre pega a 1ª cor. */
export const SERIES_DE_FATURAMENTO = [
    { chave: "maoDeObra", rotulo: "Mão de obra", cor: CORES_DO_GRAFICO.maoDeObra },
    { chave: "pecas", rotulo: "Peças", cor: CORES_DO_GRAFICO.pecas },
    { chave: "terceiros", rotulo: "Terceiros", cor: CORES_DO_GRAFICO.terceiros },
    { chave: "taxas", rotulo: "Taxas", cor: CORES_DO_GRAFICO.taxas },
] as const;
