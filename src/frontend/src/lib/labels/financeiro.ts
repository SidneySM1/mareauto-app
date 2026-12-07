// Rótulos pt-BR do módulo financeiro, espelhando `MareAuto.API.Common.Rotulos.Financeiro`.
// O integrador re-exporta em `src/lib/labels.ts`.
//
// A API já devolve `metodoRotulo`, `statusRotulo` e `vencimentoRotulo` prontos. Estes rótulos existem
// porque a tela também monta situações que NÃO vêm de uma linha da API: as opções do seletor de forma
// de pagamento, o chip da aba, o texto do estado vazio e a prévia das parcelas antes de salvar.
//
// Nomes com prefixo PAGAMENTO_/PARCELA_/COMISSAO_ de propósito: `PAYMENT_STATUS_LABELS` seria a
// quinta constante de "status" do barril de rótulos, e `PaymentStatus` (a situação da OS) já é do
// módulo `os`.
import type { CommissionStatus, PaymentChargeStatus, PaymentKind, PaymentMethod, PaymentRecordStatus, PaymentProvider, ReceivableStatus } from "@/lib/api/types";

/** Formas de pagamento (FIN-01), na ordem em que o balcão usa. */
export const PAGAMENTO_FORMA_LABELS: Record<PaymentMethod, string> = {
    Pix: "PIX",
    Cash: "Dinheiro",
    Debit: "Cartão de débito",
    Credit: "Cartão de crédito",
    Transfer: "Transferência",
    Boleto: "Boleto",
    Check: "Cheque",
    Other: "Outra forma",
};

/** Ordem do seletor: PIX primeiro porque é o que mais entra; "Outra forma" por último. */
export const PAGAMENTO_FORMAS: PaymentMethod[] = ["Pix", "Cash", "Debit", "Credit", "Transfer", "Boleto", "Check", "Other"];

export const PAGAMENTO_NATUREZA_LABELS: Record<PaymentKind, string> = {
    Advance: "Sinal",
    Settlement: "Pagamento",
    Refund: "Estorno",
};

export const PAGAMENTO_STATUS_LABELS: Record<PaymentRecordStatus, string> = {
    Paid: "Recebido",
    Refunded: "Estornado",
    Cancelled: "Cancelado",
};

/** Cor do selo por situação da LINHA de pagamento (tokens do Badge; nunca cor literal). */
export const PAGAMENTO_STATUS_COLORS: Record<PaymentRecordStatus, "success" | "warning" | "gray"> = {
    Paid: "success",
    Refunded: "warning",
    Cancelled: "gray",
};

export const PARCELA_STATUS_LABELS: Record<ReceivableStatus, string> = {
    Pending: "Em aberto",
    Paid: "Quitada",
    Overdue: "Vencida",
    Cancelled: "Cancelada",
};

export const PARCELA_STATUS_COLORS: Record<ReceivableStatus, "blue" | "success" | "error" | "gray"> = {
    Pending: "blue",
    Paid: "success",
    Overdue: "error",
    Cancelled: "gray",
};

export const COMISSAO_STATUS_LABELS: Record<CommissionStatus, string> = {
    Pending: "Pendente",
    Approved: "Aprovada",
    Paid: "Paga",
};

export const COMISSAO_STATUS_COLORS: Record<CommissionStatus, "warning" | "blue" | "success"> = {
    Pending: "warning",
    Approved: "blue",
    Paid: "success",
};

/** Quem gera o PIX da oficina (INTEGRACOES §7). */
export const PIX_PROVEDOR_LABELS: Record<PaymentProvider, string> = {
    Static: "Sem intermediário",
    Asaas: "Asaas",
    Stripe: "Stripe",
};

/** Situação da COBRANÇA emitida — não é a do recebimento. */
export const COBRANCA_STATUS_LABELS: Record<PaymentChargeStatus, string> = {
    Pending: "Esperando pagamento",
    Paid: "Pago",
    Expired: "QR vencido",
    Cancelled: "Cancelada",
    Failed: "Recusada",
};

export const COBRANCA_STATUS_COLORS: Record<PaymentChargeStatus, "blue" | "success" | "warning" | "gray" | "error"> = {
    Pending: "blue",
    Paid: "success",
    Expired: "warning",
    Cancelled: "gray",
    Failed: "error",
};

export const formaDePagamento = (metodo: PaymentMethod) => PAGAMENTO_FORMA_LABELS[metodo] ?? metodo;
export const naturezaDoPagamento = (tipo: PaymentKind) => PAGAMENTO_NATUREZA_LABELS[tipo] ?? tipo;
export const statusDoPagamento = (status: PaymentRecordStatus) => PAGAMENTO_STATUS_LABELS[status] ?? status;
export const statusDaParcela = (status: ReceivableStatus) => PARCELA_STATUS_LABELS[status] ?? status;
export const statusDaComissao = (status: CommissionStatus) => COMISSAO_STATUS_LABELS[status] ?? status;

/** Formas que aceitam parcelamento (FIN-01: só o crédito, 1–12×). */
export const aceitaParcelamento = (metodo: PaymentMethod) => metodo === "Credit";

/** Formas que pedem referência (txid, NSU, número do cheque) — a chave da conciliação manual. */
export const pedeReferencia = (metodo: PaymentMethod) => metodo === "Pix" || metodo === "Transfer" || metodo === "Boleto" || metodo === "Check";

/** Abas de `/financeiro` (TELAS §3.20), na ordem em que a oficina usa. */
export const ABAS_DO_FINANCEIRO = [
    { id: "hoje", label: "Hoje", href: "/financeiro" },
    { id: "receber", label: "A receber", href: "/financeiro/receber" },
    { id: "comissoes", label: "Comissões", href: "/financeiro/comissoes" },
] as const;

export type AbaDoFinanceiro = (typeof ABAS_DO_FINANCEIRO)[number]["id"];

/** Filtros do painel A receber e as situações que cada um pede à API. */
export const FILTROS_DE_RECEBER = [
    { id: "abertas", label: "Em aberto" },
    { id: "vencidas", label: "Vencidas" },
    { id: "quitadas", label: "Quitadas" },
    { id: "todas", label: "Todas" },
] as const;

export type FiltroDeReceber = (typeof FILTROS_DE_RECEBER)[number]["id"];

export const STATUS_DO_FILTRO: Record<FiltroDeReceber, ReceivableStatus[] | null> = {
    abertas: ["Pending", "Overdue"],
    vencidas: ["Overdue"],
    quitadas: ["Paid"],
    todas: null,
};

/** Data sem hora (`YYYY-MM-DD`) como a tela mostra ("06/03/2027"); "—" quando não há. */
export function dataDeVencimento(iso: string | null | undefined): string {
    if (!iso) return "—";
    // Só a parte da data: `new Date("2027-03-06")` é UTC e viraria 05/03 em fuso negativo.
    const [ano, mes, dia] = iso.slice(0, 10).split("-");
    if (!ano || !mes || !dia) return "—";
    return `${dia}/${mes}/${ano}`;
}

/** "vence em 9 dias", "vence hoje", "venceu há 3 dias" — o mesmo texto do back. */
export function vencimentoDaParcela(diasDeAtraso: number | null | undefined): string {
    if (diasDeAtraso === null || diasDeAtraso === undefined) return "sem prazo";
    if (diasDeAtraso === 0) return "vence hoje";
    if (diasDeAtraso === -1) return "vence amanhã";
    if (diasDeAtraso < -1) return `vence em ${-diasDeAtraso} dias`;
    if (diasDeAtraso === 1) return "venceu ontem";
    return `venceu há ${diasDeAtraso} dias`;
}

/**
 * Urgência do vencimento para a cor do texto na lista. O nome leva "DaParcela" porque
 * `tomDoVencimento` já existe em `labels/garantia.ts` com outra assinatura (dias PARA vencer, e não
 * dias DE atraso) — e os dois arquivos são re-exportados no mesmo barril `lib/labels.ts`.
 */
export function tomDoVencimentoDaParcela(diasDeAtraso: number | null | undefined): "default" | "warning" | "error" {
    if (diasDeAtraso === null || diasDeAtraso === undefined) return "default";
    if (diasDeAtraso > 0) return "error";
    return diasDeAtraso >= -7 ? "warning" : "default";
}

/** `AAAA-MM` de hoje — o período que a tela de comissões abre. */
export function periodoAtual(hoje = new Date()): string {
    return `${hoje.getFullYear()}-${String(hoje.getMonth() + 1).padStart(2, "0")}`;
}

const MESES = ["janeiro", "fevereiro", "março", "abril", "maio", "junho", "julho", "agosto", "setembro", "outubro", "novembro", "dezembro"];

/** "dezembro de 2026" a partir de `AAAA-MM`; devolve o próprio texto se não for período. */
export function rotuloDoPeriodo(periodo: string | null | undefined): string {
    if (!periodo || periodo.length !== 7 || periodo[4] !== "-") return periodo ?? "";
    const ano = Number(periodo.slice(0, 4));
    const mes = Number(periodo.slice(5));
    if (!Number.isFinite(ano) || !Number.isFinite(mes) || mes < 1 || mes > 12) return periodo;
    return `${MESES[mes - 1]} de ${ano}`;
}

/** Últimos `quantos` períodos (`AAAA-MM`), do mais recente — alimenta o seletor de período. */
export function periodosRecentes(quantos = 12, hoje = new Date()): string[] {
    const lista: string[] = [];
    for (let i = 0; i < quantos; i++) {
        const data = new Date(hoje.getFullYear(), hoje.getMonth() - i, 1);
        lista.push(`${data.getFullYear()}-${String(data.getMonth() + 1).padStart(2, "0")}`);
    }
    return lista;
}

/**
 * Divide um saldo em `quantidade` parcelas que SOMAM o saldo (o centavo da sobra vai na última), com
 * vencimentos de mês em mês. É a MESMA conta do backend (`ReceivableService.MontarParcelas`): a
 * prévia na tela precisa bater com o que vai ser gravado, senão o passo Pagamento mostra 333,33 e o
 * servidor grava 333,34 na última.
 */
export function dividirEmParcelas(saldo: number, quantidade: number, primeiroVencimento: string): { vencimento: string; valor: number }[] {
    const qtd = Math.max(1, Math.min(24, Math.trunc(quantidade)));
    const centavos = Math.round(saldo * 100);
    const base = Math.floor(centavos / qtd);
    const parcelas: { vencimento: string; valor: number }[] = [];

    for (let i = 0; i < qtd; i++) {
        const ultima = i === qtd - 1;
        const valor = ultima ? centavos - base * (qtd - 1) : base;
        parcelas.push({ vencimento: somarMeses(primeiroVencimento, i), valor: valor / 100 });
    }
    return parcelas;
}

/** `YYYY-MM-DD` + n meses, sem passar por Date (fuso não entra na conta de vencimento). */
export function somarMeses(iso: string, meses: number): string {
    const [ano, mes, dia] = iso.slice(0, 10).split("-").map(Number);
    if (!ano || !mes || !dia) return iso;
    const total = ano * 12 + (mes - 1) + meses;
    const novoAno = Math.floor(total / 12);
    const novoMes = (total % 12) + 1;
    // Dia 31 em mês de 30 cai no último dia do mês, como qualquer carnê de papel faz.
    const ultimoDia = new Date(Date.UTC(novoAno, novoMes, 0)).getUTCDate();
    const novoDia = Math.min(dia, ultimoDia);
    return `${novoAno}-${String(novoMes).padStart(2, "0")}-${String(novoDia).padStart(2, "0")}`;
}

/** `YYYY-MM-DD` de hoje + n dias, no fuso local (é data de balcão, não instante). */
export function hojeMaisDias(dias = 0, hoje = new Date()): string {
    const data = new Date(hoje.getFullYear(), hoje.getMonth(), hoje.getDate() + dias);
    return `${data.getFullYear()}-${String(data.getMonth() + 1).padStart(2, "0")}-${String(data.getDate()).padStart(2, "0")}`;
}

/** Dias padrão do primeiro vencimento do "pagar depois" (o mesmo do backend). */
export const DIAS_PADRAO_DO_VENCIMENTO = 30;

/** Teto de parcelas de um acordo (o mesmo do backend). */
export const MAX_PARCELAS_DO_ACORDO = 24;

/** Limite do motivo de estorno/cancelamento (coluna `Notes` tem 500). */
export const MAX_MOTIVO_FINANCEIRO = 500;
