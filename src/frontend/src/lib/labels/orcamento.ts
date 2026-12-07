// Rótulos pt-BR do módulo `orcamento` (DOMINIO §7), espelhando `MareAuto.API.Common.Rotulos.Orcamento`.
// O texto aqui é lido pela OFICINA e pelo CLIENTE (link público), então nada de jargão de banco:
// `Optional` é "Pode esperar", `Deferred` é "Fica para depois".
//
// O INTEGRADOR re-exporta este arquivo em `src/lib/labels.ts` (PLANO §3).
import type {
    ApprovalStatus,
    BlockReason,
    DecisionChannel,
    ExecutionStatus,
    PartSourcing,
    QuoteItemSource,
    QuoteItemType,
    QuoteRejectionReason,
    QuoteStatus,
    Urgency,
} from "@/lib/api/types";

export const QUOTE_STATUS_LABELS: Record<QuoteStatus, string> = {
    Draft: "Rascunho",
    Sent: "Enviado",
    PartiallyApproved: "Aprovado em parte",
    Approved: "Aprovado",
    Rejected: "Recusado",
    Expired: "Vencido",
    Superseded: "Substituído",
};

/** Cor do `Badge` por situação do orçamento (mesma paleta semântica do StatusBadge da OS). */
export const QUOTE_STATUS_COLORS: Record<QuoteStatus, "gray" | "brand" | "warning" | "success" | "error" | "purple"> = {
    Draft: "gray",
    Sent: "warning",
    PartiallyApproved: "purple",
    Approved: "success",
    Rejected: "error",
    Expired: "warning",
    Superseded: "gray",
};

export const QUOTE_ITEM_TYPE_LABELS: Record<QuoteItemType, string> = {
    Labor: "Serviço",
    Part: "Peça",
    Fee: "Taxa",
    Discount: "Desconto",
    ThirdParty: "Serviço de terceiro",
};

export const QUOTE_ITEM_SOURCE_LABELS: Record<QuoteItemSource, string> = {
    Manual: "Manual",
    Kit: "Kit",
    Radar: "Radar",
    Ai: "Sugerido pela IA",
    Checklist: "Checklist",
    Warranty: "Garantia",
};

/** Urgência como o cliente lê no link (TELAS §3.32). O rótulo global está em `labels/base.ts`. */
export const URGENCY_COLORS: Record<Urgency, "error" | "warning" | "gray"> = {
    Safety: "error",
    Recommended: "warning",
    Optional: "gray",
};

/** Explicação curta da urgência, mostrada ao cliente sob o selo. */
export const URGENCY_HINTS: Record<Urgency, string> = {
    Safety: "Afeta a segurança: recomendamos fazer agora.",
    Recommended: "Melhor fazer agora para evitar custo maior depois.",
    Optional: "Pode ficar para a próxima visita.",
};

/** Os dois blocos do link público (TELAS §3.32). */
export const GRUPO_PUBLICO_LABELS = {
    recomendadoAgora: "Recomendado agora",
    podeEsperar: "Pode esperar",
} as const;

export const APPROVAL_STATUS_LABELS: Record<ApprovalStatus, string> = {
    Pending: "Aguardando cliente",
    Approved: "Aprovado",
    Rejected: "Recusado",
    Deferred: "Fica para depois",
};

export const APPROVAL_STATUS_COLORS: Record<ApprovalStatus, "gray" | "success" | "error" | "warning"> = {
    Pending: "warning",
    Approved: "success",
    Rejected: "error",
    Deferred: "gray",
};

export const ITEM_EXECUCAO_LABELS: Record<ExecutionStatus, string> = {
    NotStarted: "A fazer",
    InProgress: "Em execução",
    Blocked: "Parado",
    Done: "Feito",
    Skipped: "Não executado",
};

export const ITEM_EXECUCAO_COLORS: Record<ExecutionStatus, "gray" | "brand" | "orange" | "success" | "error"> = {
    NotStarted: "gray",
    InProgress: "brand",
    Blocked: "orange",
    Done: "success",
    Skipped: "error",
};

export const ITEM_BLOQUEIO_LABELS: Record<BlockReason, string> = {
    Part: "Aguardando peça",
    ThirdParty: "No terceiro",
    Approval: "Aguardando aprovação",
};

export const PART_SOURCING_LABELS: Record<PartSourcing, string> = {
    Stock: "Do estoque",
    Purchase: "Comprar",
    CustomerSupplied: "Peça do cliente",
};

/** Motivos de recusa nas palavras do cliente — os chips de TELAS §3.32, nesta ordem. */
export const QUOTE_REJECTION_REASON_LABELS: Record<QuoteRejectionReason, string> = {
    TooExpensive: "Achei caro",
    WillThink: "Vou pensar",
    Elsewhere: "Vou fazer em outro lugar",
    Other: "Outro",
};

export const QUOTE_REJECTION_REASONS: QuoteRejectionReason[] = ["TooExpensive", "WillThink", "Elsewhere", "Other"];

/** Validades oferecidas na folha de envio (TELAS §3.7). */
export const VALIDADES_SUGERIDAS = [3, 7, 15] as const;

/** Canal da decisão no registro manual (API §8). */
export const DECISION_CHANNEL_MANUAL: DecisionChannel[] = ["WhatsApp", "Phone", "InPerson"];

export const quoteStatusLabel = (status: QuoteStatus) => QUOTE_STATUS_LABELS[status] ?? status;
export const quoteItemTypeLabel = (tipo: QuoteItemType) => QUOTE_ITEM_TYPE_LABELS[tipo] ?? tipo;
export const approvalStatusLabel = (status: ApprovalStatus) => APPROVAL_STATUS_LABELS[status] ?? status;
export const executionStatusLabel = (status: ExecutionStatus) => ITEM_EXECUCAO_LABELS[status] ?? status;
export const blockReasonLabel = (motivo: BlockReason) => ITEM_BLOQUEIO_LABELS[motivo] ?? motivo;
export const partSourcingLabel = (origem: PartSourcing) => PART_SOURCING_LABELS[origem] ?? origem;
export const quoteRejectionReasonLabel = (motivo: QuoteRejectionReason) => QUOTE_REJECTION_REASON_LABELS[motivo] ?? motivo;

/**
 * "Aguardando cliente há 2 h" (TELAS §3.7). Mostra em minutos até 1 h, em horas até 48 h e em dias
 * depois disso — o que a Recepção precisa saber é se vale ligar agora.
 */
export function aguardandoHa(enviadoEm: string | null | undefined, agora: Date = new Date()): string | null {
    if (!enviadoEm) return null;
    const enviado = new Date(enviadoEm).getTime();
    if (Number.isNaN(enviado)) return null;

    const minutos = Math.max(0, Math.floor((agora.getTime() - enviado) / 60_000));
    if (minutos < 60) return `${minutos} min`;

    const horas = Math.floor(minutos / 60);
    if (horas < 48) return `${horas} h`;

    return `${Math.floor(horas / 24)} dias`;
}

/** Depois de 24 h sem resposta a linha ganha borda de atenção (ORC-04). */
export function esperandoDemais(enviadoEm: string | null | undefined, agora: Date = new Date()): boolean {
    if (!enviadoEm) return false;
    const enviado = new Date(enviadoEm).getTime();
    if (Number.isNaN(enviado)) return false;
    return agora.getTime() - enviado >= 24 * 60 * 60 * 1000;
}

/** Dias que faltam para vencer; negativo quando já venceu. `null` sem validade. */
export function diasParaVencer(validoAte: string | null | undefined, agora: Date = new Date()): number | null {
    if (!validoAte) return null;
    const limite = new Date(validoAte).getTime();
    if (Number.isNaN(limite)) return null;
    return Math.ceil((limite - agora.getTime()) / (24 * 60 * 60 * 1000));
}

/** Texto da validade para o cabeçalho: "vale até 13/12" ou "venceu em 06/12". */
export function validadeLabel(validoAte: string | null | undefined, agora: Date = new Date()): string | null {
    if (!validoAte) return null;
    const data = new Date(validoAte);
    if (Number.isNaN(data.getTime())) return null;
    const curta = data.toLocaleDateString("pt-BR", { day: "2-digit", month: "2-digit" });
    return data.getTime() < agora.getTime() ? `venceu em ${curta}` : `vale até ${curta}`;
}
