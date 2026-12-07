// Rótulos pt-BR do módulo `niveis` (NIVEIS.md; API §25): métricas, operadores de regra, benefícios
// do cliente, efeitos da equipe e as cores dos selos.
//
// TODO nome aqui leva o prefixo `NIV_` / `niv`. Com `export *` no barril `lib/labels.ts`, nome
// repetido em dois módulos não dá erro de compilação — só deixa o nome INDEFINIDO em quem importa
// do barril (lição da Onda 2b). Este módulo foi escrito em paralelo com o backend dos níveis, então
// o prefixo é a garantia.
//
// O QUE NÃO ESTÁ AQUI, de propósito: a LISTA DE MÉTRICAS. O catálogo vem da API
// (`metricas:[{campo, rotulo, tipo, unidade}]`, API §25.1) e é dele que o editor de regra é
// montado. `NIV_METRICA_LABELS` abaixo é só RESERVA — rótulo para quando a resposta vier sem
// `rotulo` e para o histórico, que guarda o nome do campo. Acrescentar métrica é mudança de
// backend, nunca de front.
import type { BadgeColors } from "@/components/base/badges/badge-types";
import type { BeneficioChave, EfeitoChave, FonteDeBeneficio, MetricaDeNivel, NoDeRegra, OperadorDeRegra, TipoDeMetrica } from "@/lib/api/niveis";
import { formatKm } from "@/utils/km";
import { formatMoney } from "@/utils/money";

/** As duas abas da tela `/configuracoes/niveis`; o `id` vive na URL (`?aba=equipe`). */
export const NIV_ABAS = [
    { id: "cliente", label: "Cliente" },
    { id: "equipe", label: "Equipe" },
] as const;

export type AbaDeNiveis = (typeof NIV_ABAS)[number]["id"];

export function nivAbaLabel(id: string): string {
    return NIV_ABAS.find((a) => a.id === id)?.label ?? id;
}

// ── Operadores de regra ───────────────────────────────────────────────────

/**
 * O rótulo do operador é lido em voz alta na frase da condição: "Serviços em 12 meses · pelo menos ·
 * 3". Por isso "pelo menos" e "no máximo" em vez de "≥" e "≤" — quem configura é o dono da oficina,
 * não um programador. O símbolo volta no RESUMO da regra (`nivDescreverRegra`), onde o espaço é
 * curto e a frase já tem contexto.
 */
export const NIV_OPERADOR_LABELS: Record<OperadorDeRegra, string> = {
    "=": "igual a",
    "!=": "diferente de",
    ">": "mais que",
    ">=": "pelo menos",
    "<": "menos que",
    "<=": "no máximo",
    contem: "contém",
};

export const NIV_OPERADOR_SIMBOLOS: Record<OperadorDeRegra, string> = {
    "=": "=",
    "!=": "≠",
    ">": ">",
    ">=": "≥",
    "<": "<",
    "<=": "≤",
    contem: "contém",
};

export function nivOperadorLabel(op: string | null | undefined): string {
    if (!op) return NIV_OPERADOR_LABELS["="];
    return NIV_OPERADOR_LABELS[op as OperadorDeRegra] ?? op;
}

/**
 * Quais operadores fazem sentido por tipo de campo. Booleano só aceita igualdade ("não
 * inadimplente"); texto aceita "contém"; número aceita os de ordem. Oferecer ">" para um booleano
 * deixa a oficina montar condição que nunca bate e ninguém descobre por quê.
 */
export const NIV_OPERADORES_POR_TIPO: Record<TipoDeMetrica, OperadorDeRegra[]> = {
    numero: [">=", ">", "=", "!=", "<=", "<"],
    dinheiro: [">=", ">", "=", "!=", "<=", "<"],
    percentual: [">=", ">", "=", "!=", "<=", "<"],
    booleano: ["=", "!="],
    texto: ["=", "!=", "contem"],
    data: [">=", "<=", "=", "!="],
};

export function nivOperadoresDe(metrica: MetricaDeNivel | null | undefined): OperadorDeRegra[] {
    return NIV_OPERADORES_POR_TIPO[metrica?.tipo ?? "numero"] ?? NIV_OPERADORES_POR_TIPO.numero;
}

export const NIV_MODO_LABELS: Record<"e" | "ou", string> = {
    e: "Todas as condições",
    ou: "Qualquer uma das condições",
};

/** Texto curto do modo, para a junção da frase ("3 serviços **e** não inadimplente"). */
export const NIV_MODO_JUNCAO: Record<"e" | "ou", string> = { e: "e", ou: "ou" };

// ── Métricas (rótulo de reserva — o catálogo vem da API) ──────────────────

export const NIV_METRICA_LABELS: Record<string, string> = {
    // Cliente (janela de 12 meses, NIVEIS §1.2)
    valorGasto12m: "Valor gasto em 12 meses",
    servicos12m: "Serviços em 12 meses",
    tempoDeCasaMeses: "Tempo de casa",
    veiculosAtivos: "Veículos ativos",
    aderenciaPreventiva: "Aderência ao plano preventivo",
    npsMedio: "Nota média na pesquisa",
    indicacoesConvertidas: "Indicações que viraram cliente",
    inadimplente: "Inadimplente",
    // Equipe (janela de 90 dias, NIVEIS §3.2). `npsMedio` é o mesmo nome de campo dos dois lados,
    // com sentido diferente ("nota das ordens dele"); o rótulo de verdade vem da API, por lado.
    ordensConcluidas: "Ordens concluídas",
    aderenciaTempoPadrao: "Aderência ao tempo padrão",
    retornoGarantia: "Retorno em garantia",
    checklistsCompletos: "Checklists completos",
    prazoCumprido: "Prazo cumprido",
};

export function nivMetricaLabel(campo: string | null | undefined): string {
    if (!campo) return "—";
    return NIV_METRICA_LABELS[campo] ?? campo;
}

export const NIV_TIPO_DE_METRICA_LABELS: Record<TipoDeMetrica, string> = {
    numero: "Número",
    dinheiro: "Valor em reais",
    percentual: "Percentual",
    booleano: "Sim ou não",
    texto: "Texto",
    data: "Data",
};

/** "Sim"/"Não" para booleano — o valor da condição é escolhido nesses termos, não em true/false. */
export const NIV_BOOLEANO_OPCOES = [
    { id: "sim", label: "Sim" },
    { id: "nao", label: "Não" },
] as const;

/** Formata o valor de uma métrica no tipo dela (R$, %, 12.500 km, Sim/Não). */
export function nivFormatarValor(valor: number | boolean | string | null | undefined, metrica?: { tipo?: TipoDeMetrica; unidade?: string | null }): string {
    if (valor === null || valor === undefined || valor === "") return "—";
    if (typeof valor === "boolean") return valor ? "Sim" : "Não";

    const tipo = metrica?.tipo ?? "numero";
    const unidade = metrica?.unidade ?? null;

    if (typeof valor === "number") {
        if (tipo === "dinheiro") return formatMoney(valor);
        if (tipo === "percentual") return `${valor.toLocaleString("pt-BR", { maximumFractionDigits: 2 })}%`;
        if (unidade === "km") return formatKm(valor);
        const numero = valor.toLocaleString("pt-BR", { maximumFractionDigits: 2 });
        return unidade ? `${numero} ${unidade}` : numero;
    }

    return String(valor);
}

/**
 * A regra em português, para o resumo da linha e para a prévia antes de salvar — o mesmo texto que
 * `RegrasDeNivel.Descrever` gera no backend para o histórico. Regra sem condição é "sem regra", e
 * isso NÃO quer dizer "todo mundo": condição nenhuma nunca bate (NIVEIS §2.2).
 */
export function nivDescreverRegra(regra: NoDeRegra | null | undefined, rotulos?: Record<string, string>): string {
    if (!regra) return "sem regra";

    const rotulo = (campo: string) => rotulos?.[campo] ?? nivMetricaLabel(campo);

    if (regra.condicoes) {
        const filhos = regra.condicoes;
        if (filhos.length === 0) return "sem regra";
        const juncao = ` ${NIV_MODO_JUNCAO[regra.modo === "ou" ? "ou" : "e"]} `;
        return filhos.map((filho) => (filho.condicoes ? `(${nivDescreverRegra(filho, rotulos)})` : nivDescreverRegra(filho, rotulos))).join(juncao);
    }

    if (!regra.campo) return "sem regra";
    const nome = rotulo(regra.campo);
    if (typeof regra.valor === "boolean") return regra.valor ? nome : `não ${nome.toLocaleLowerCase("pt-BR")}`;

    const simbolo = NIV_OPERADOR_SIMBOLOS[(regra.op ?? "=") as OperadorDeRegra] ?? regra.op ?? "=";
    const valor = typeof regra.valor === "number" ? regra.valor.toLocaleString("pt-BR", { maximumFractionDigits: 2 }) : (regra.valor ?? "?");
    return `${nome} ${simbolo} ${valor}`;
}

// ── Benefícios do cliente (NIVEIS §1.4) ──────────────────────────────────

/** Como o campo do benefício é editado. */
export type NivCampoDeBeneficio = "percentual" | "inteiro" | "km" | "lista" | "booleano";

export interface NivBeneficio {
    chave: BeneficioChave;
    rotulo: string;
    /** Uma linha dizendo ONDE o benefício age — sem isso o dono não sabe o que o campo faz. */
    descricao: string;
    campo: NivCampoDeBeneficio;
    sufixo?: string;
}

export const NIV_BENEFICIOS: NivBeneficio[] = [
    {
        chave: "descontoPercentual",
        rotulo: "Desconto automático",
        descricao: "O orçamento já sugere este percentual. O desconto manual do cliente continua valendo, e o maior vence.",
        campo: "percentual",
    },
    {
        chave: "prioridadeAgenda",
        rotulo: "Prioridade na agenda",
        descricao: "Encaixe e lista de espera ordenam por este peso antes da ordem de chegada.",
        campo: "inteiro",
    },
    {
        chave: "garantiaDias",
        rotulo: "Garantia estendida (dias)",
        descricao: "Soma estes dias à garantia padrão do item, na entrega.",
        campo: "inteiro",
        sufixo: "dias",
    },
    {
        chave: "garantiaKm",
        rotulo: "Garantia estendida (km)",
        descricao: "Soma estes quilômetros à garantia padrão do item.",
        campo: "km",
        sufixo: "km",
    },
    {
        chave: "cortesias",
        rotulo: "Cortesias",
        descricao: "Aparecem no check-in para a recepção oferecer (leva-e-traz, lavagem, café).",
        campo: "lista",
    },
    {
        chave: "pesoRadar",
        rotulo: "Peso no Radar",
        descricao: "Sugestão deste cliente sobe na fila do Radar.",
        campo: "inteiro",
    },
    {
        chave: "avisarSubida",
        rotulo: "Avisar o cliente",
        descricao: "Mensagem comemorativa quando ele sobe. Só vai para quem aceitou receber mensagens de relacionamento.",
        campo: "booleano",
    },
];

export function nivBeneficioLabel(chave: string): string {
    return NIV_BENEFICIOS.find((b) => b.chave === chave)?.rotulo ?? chave;
}

/**
 * Valor do benefício no formato de quem lê: "15%", "30 dias", "2.000 km", "Sim", "Leva-e-traz,
 * Lavagem". É o texto que aparece ao lado da fonte na ficha do cliente — e é ele que explica por que
 * o desconto é 15% e não 10%.
 */
export function nivFormatarBeneficio(chave: string, valor: number | string | boolean | string[] | null): string {
    if (Array.isArray(valor)) return valor.length === 0 ? "—" : valor.join(", ");
    if (valor === null || valor === undefined || valor === "") return "—";
    if (typeof valor === "boolean") return valor ? "Sim" : "Não";

    const campo = NIV_BENEFICIOS.find((b) => b.chave === chave)?.campo ?? NIV_EFEITOS.find((e) => e.chave === chave)?.campo;
    if (typeof valor === "number") {
        if (campo === "percentual") return `${valor.toLocaleString("pt-BR", { maximumFractionDigits: 2 })}%`;
        if (campo === "km") return formatKm(valor);
        const numero = valor.toLocaleString("pt-BR", { maximumFractionDigits: 2 });
        const sufixo = NIV_BENEFICIOS.find((b) => b.chave === chave)?.sufixo;
        return sufixo && sufixo !== "km" ? `${numero} ${sufixo}` : numero;
    }

    return String(valor);
}

/** Rótulos por chave, no formato que `resolverBeneficios` aceita. */
export const NIV_BENEFICIO_ROTULOS: Partial<Record<BeneficioChave, string>> = Object.fromEntries(NIV_BENEFICIOS.map((b) => [b.chave, b.rotulo]));

export const NIV_MAX_CORTESIAS = 10;
export const NIV_MAX_TAMANHO_CORTESIA = 40;

// ── Efeitos do nível da equipe (NIVEIS §3.3) ─────────────────────────────

export interface NivEfeito {
    chave: EfeitoChave;
    rotulo: string;
    descricao: string;
    campo: NivCampoDeBeneficio;
    /** Depende de outro módulo estar ligado — a tela diz isso em vez de prometer. */
    exigeFinanceiro?: boolean;
}

export const NIV_EFEITOS: NivEfeito[] = [
    {
        chave: "comissaoPercentual",
        rotulo: "Comissão do nível",
        descricao: "Soma ao percentual do serviço no cálculo da comissão.",
        campo: "percentual",
        exigeFinanceiro: true,
    },
    {
        chave: "limiteDeDesconto",
        rotulo: "Pode dar desconto até",
        descricao: "Autonomia de desconto no orçamento, sem pedir aprovação.",
        campo: "percentual",
    },
    {
        chave: "pesoNaAtribuicao",
        rotulo: "Peso na sugestão de atribuição",
        descricao: "Ao distribuir a ordem, quem tem o peso maior aparece primeiro. 0 = sem preferência.",
        campo: "inteiro",
    },
    {
        chave: "podeMarcarProntoSemConferencia",
        rotulo: "Marca “Pronto” sem conferência",
        descricao: "Dispensa a conferência de outra pessoa antes de liberar o veículo.",
        campo: "booleano",
    },
];

export function nivEfeitoLabel(chave: string): string {
    return NIV_EFEITOS.find((e) => e.chave === chave)?.rotulo ?? chave;
}

// ── Fonte do benefício efetivo (NIVEIS §2.4) ─────────────────────────────

/**
 * O rótulo da fonte não é decorativo: é o que explica por que o desconto é 15% e não 10%. O nome do
 * lado VIP é configurável pela oficina, então entra por parâmetro.
 */
export function nivFonteLabel(fonte: FonteDeBeneficio, nomeVip = "Cliente+"): string {
    return fonte === "vip" ? nomeVip : "Degrau";
}

export const NIV_FONTE_BADGE: Record<FonteDeBeneficio, BadgeColors> = { degrau: "gray", vip: "brand" };

// ── Cores dos selos ───────────────────────────────────────────────────────

/**
 * A cor do degrau é DADO (a oficina escolhe), mas o front não pinta com hex solto: cada opção aponta
 * para uma cor de `Badge`, que já tem par claro/escuro resolvido pelos tokens (CONTEXTO §5.1 proíbe
 * `bg-amber-500` na mão). O valor gravado é o `id` daqui.
 *
 * `nivCorBadge` ainda entende o nome em inglês da paleta ("slate", "amber") e qualquer coisa que o
 * backend tenha semeado; cor crua (`#rrggbb`) cai em `nivCorCrua`, que o selo aplica no pontinho —
 * mesmo caminho da cor de calendário do mecânico, que também é dado.
 */
export const NIV_CORES = [
    { id: "#6b7280", rotulo: "Cinza", badge: "gray" },
    { id: "#667085", rotulo: "Cinza-chumbo", badge: "gray" },
    { id: "#64748b", rotulo: "Cinza-azulado", badge: "slate" },
    { id: "#94a3b8", rotulo: "Prata", badge: "slate" },
    { id: "#f59e0b", rotulo: "Âmbar", badge: "warning" },
    { id: "#b54708", rotulo: "Terracota", badge: "orange" },
    { id: "#f97316", rotulo: "Laranja", badge: "orange" },
    { id: "#22c55e", rotulo: "Verde", badge: "success" },
    { id: "#175cd3", rotulo: "Azul", badge: "blue" },
    { id: "#0ea5e9", rotulo: "Celeste", badge: "sky" },
    { id: "#0e7490", rotulo: "Azul-petróleo (da oficina)", badge: "brand" },
    { id: "#6366f1", rotulo: "Anil", badge: "indigo" },
    { id: "#7c3aed", rotulo: "Violeta", badge: "purple" },
    { id: "#ec4899", rotulo: "Rosa", badge: "pink" },
    { id: "#ef4444", rotulo: "Vermelho", badge: "error" },
] as const satisfies readonly { id: string; rotulo: string; badge: BadgeColors }[];

export type NivCorId = (typeof NIV_CORES)[number]["id"];

/** Nomes que o backend pode ter semeado, apontando para a cor de `Badge` equivalente. */
const APELIDOS_DE_COR: Record<string, BadgeColors> = {
    gray: "gray",
    grey: "gray",
    neutral: "gray",
    cinza: "gray",
    slate: "slate",
    "cinza-azulado": "slate",
    amber: "warning",
    yellow: "warning",
    warning: "warning",
    ambar: "warning",
    green: "success",
    emerald: "success",
    success: "success",
    verde: "success",
    blue: "blue",
    azul: "blue",
    sky: "sky",
    indigo: "indigo",
    purple: "purple",
    violet: "purple",
    roxo: "purple",
    fuchsia: "pink",
    pink: "pink",
    rosa: "pink",
    orange: "orange",
    laranja: "orange",
    red: "error",
    error: "error",
    vermelho: "error",
    brand: "brand",
    teal: "brand",
    marca: "brand",
};

/**
 * A cor de `Badge` que veste o selo. Hex da paleta cai na família certa; hex de fora cai em cinza e
 * a cor crua vai para o pontinho (ver `nivCorCrua`), que é onde a escolha da oficina aparece sem
 * risco de contraste. Nome em inglês ou em português também é entendido, para o selo não ficar sem
 * cor se o backend gravar "slate" em vez de "#64748b".
 */
export function nivCorBadge(cor: string | null | undefined, padrao: BadgeColors = "gray"): BadgeColors {
    if (!cor) return padrao;
    const chave = cor.trim().toLowerCase();
    const daPaleta = NIV_CORES.find((c) => c.id === chave);
    if (daPaleta) return daPaleta.badge;
    return APELIDOS_DE_COR[chave] ?? padrao;
}

/** Cor que dá para aplicar em `style` (hex, rgb() ou var()); `null` quando é nome de paleta. */
export function nivCorCrua(cor: string | null | undefined): string | null {
    if (!cor) return null;
    const limpa = cor.trim();
    if (/^#[0-9a-f]{3,8}$/i.test(limpa)) return limpa;
    if (/^(rgb|hsl)a?\(/i.test(limpa) || limpa.startsWith("var(")) return limpa;
    return null;
}

/**
 * Opções do `Select` de cor, com a cor ATUAL garantida na lista. Sem isto, um degrau gravado com
 * um hex fora da paleta abriria o `Select` vazio — e o react-aria trata `value` fora de `options`
 * como "nada escolhido", que é a tela mentindo sobre o que está salvo.
 */
export function nivOpcoesDeCor(cor: string | null | undefined): { id: string; label: string }[] {
    const opcoes = NIV_CORES.map((c) => ({ id: c.id, label: c.rotulo }));
    const atual = cor?.trim();
    if (atual && !NIV_CORES.some((c) => c.id === atual.toLowerCase())) return [{ id: atual, label: nivCorLabel(atual) }, ...opcoes];
    return opcoes;
}

export function nivCorLabel(cor: string | null | undefined): string {
    if (!cor) return NIV_CORES[0].rotulo;
    const chave = cor.trim().toLowerCase();
    const daPaleta = NIV_CORES.find((c) => c.id === chave);
    if (daPaleta) return daPaleta.rotulo;
    // Hex que não está na paleta ainda precisa de um rótulo legível no `Select` — mostrar só
    // "#8a2be2" deixa a oficina sem saber que aquela é a cor atual do degrau.
    return nivCorCrua(cor) ? `Personalizada (${cor.trim()})` : cor;
}

// ── Opções fixas da tela ──────────────────────────────────────────────────

/** Carência para PERDER a marca automática (NIVEIS §2.2; a escada usa 60 dias). */
/**
 * Cor padrão da marca Cliente+ quando a oficina não escolheu nenhuma: violeta. É a mesma do
 * backend (`CustomerVipSettings.CorPadrao`), e violeta de propósito — o selo da marca é
 * VISUALMENTE DISTINTO do degrau (NIVEIS §2.5), não "um degrau acima".
 */
export const COR_PADRAO_DA_MARCA = "#7c3aed";

export const NIV_CARENCIA_DIAS = [
    { id: "0", label: "Sem carência (sai no dia)" },
    { id: "15", label: "15 dias" },
    { id: "30", label: "30 dias" },
    { id: "60", label: "60 dias (padrão)" },
    { id: "90", label: "90 dias" },
] as const;

export const NIV_MAX_DEGRAUS = 8;
export const NIV_MAX_NIVEIS_DA_EQUIPE = 8;
export const NIV_MAX_TAMANHO_NOME = 30;

/** Texto único do módulo desligado — a tela não promete o que não vai funcionar (NIV-10). */
export const NIV_DESLIGADO_TITULO = "O módulo de níveis está desligado";
export const NIV_DESLIGADO_TEXTO =
    "Enquanto ele estiver desligado, nenhum selo, desconto por nível, prioridade ou comissão por nível é aplicado — nada no resto do sistema muda. Ligue em Configurações › Módulos para configurar a régua.";

export const NIV_SEM_PERMISSAO_TITULO = "Você não mexe na régua dos níveis";
export const NIV_SEM_PERMISSAO_TEXTO =
    "Ver o selo do cliente é liberado para a equipe, mas mudar os degraus, a marca Cliente+ e os níveis da equipe é do dono ou do gerente.";
