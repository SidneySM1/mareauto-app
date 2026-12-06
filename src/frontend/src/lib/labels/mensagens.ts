// Rótulos pt-BR do módulo `mensagens` (espelho de MareAuto.API.Common.Rotulos.Mensagens).
// "Mensagens" = modelos, regras e fila de saída; "Notificações" = o sino in-app (CONTEXTO §6).
// O INTEGRADOR re-exporta este arquivo em src/lib/labels.ts.
import type { Audience, NotificationChannel, NotificationSeverity, OutboxChannel, OutboxStatus, SuppressedReason, TemplateChannel, WindowKind } from "@/lib/api/types";

export const NOTIFICATION_CHANNEL_LABELS: Record<NotificationChannel, string> = {
    InApp: "Sino",
    WhatsAppCustomer: "WhatsApp do cliente",
    WhatsAppTeam: "WhatsApp da equipe",
    WhatsAppGroup: "Grupo da oficina",
    Email: "E-mail",
};

/** Versão curta para caber nos chips da tabela de regras em 390px. */
export const NOTIFICATION_CHANNEL_SHORT_LABELS: Record<NotificationChannel, string> = {
    InApp: "Sino",
    WhatsAppCustomer: "Cliente",
    WhatsAppTeam: "Equipe",
    WhatsAppGroup: "Grupo",
    Email: "E-mail",
};

export const WINDOW_KIND_LABELS: Record<WindowKind, string> = {
    Customer: "Janela do cliente (08h–20h)",
    Team: "Janela da equipe (07h–21h)",
    None: "Sem janela",
};

export const WINDOW_KIND_SHORT_LABELS: Record<WindowKind, string> = {
    Customer: "Cliente 08–20",
    Team: "Equipe 07–21",
    None: "Sem janela",
};

export const NOTIFICATION_SEVERITY_LABELS: Record<NotificationSeverity, string> = {
    Info: "Informação",
    Warning: "Atenção",
    Critical: "Crítico",
};

export const NOTIFICATION_SEVERITY_COLORS: Record<NotificationSeverity, "gray" | "warning" | "error"> = {
    Info: "gray",
    Warning: "warning",
    Critical: "error",
};

export const TEMPLATE_CHANNEL_LABELS: Record<TemplateChannel, string> = {
    WhatsApp: "WhatsApp",
    InApp: "Sino",
    Email: "E-mail",
};

export const AUDIENCE_LABELS: Record<Audience, string> = {
    Customer: "Cliente",
    Team: "Equipe",
};

export const OUTBOX_CHANNEL_LABELS: Record<OutboxChannel, string> = {
    WhatsAppText: "WhatsApp (texto)",
    WhatsAppMedia: "WhatsApp (mídia)",
    Email: "E-mail",
};

export const OUTBOX_STATUS_LABELS: Record<OutboxStatus, string> = {
    Pending: "Aguardando",
    Sending: "Enviando",
    Sent: "Enviada",
    Retry: "Vai tentar de novo",
    Failed: "Falhou",
    Cancelled: "Cancelada",
    Suppressed: "Não enviada",
};

export const OUTBOX_STATUS_COLORS: Record<OutboxStatus, "gray" | "brand" | "warning" | "success" | "error"> = {
    Pending: "gray",
    Sending: "brand",
    Sent: "success",
    Retry: "warning",
    Failed: "error",
    Cancelled: "gray",
    Suppressed: "warning",
};

export const SUPPRESSED_REASON_LABELS: Record<SuppressedReason, string> = {
    OptOut: "Cliente pediu para não receber",
    NoConsent: "Sem consentimento",
    Dedupe: "Repetida (já avisamos)",
    Limit: "Limite semanal de marketing",
    Coalesced: "Juntada com uma mensagem mais nova",
    Cancelled: "Cancelada por alguém da equipe",
};

/** Grupos de eventos da aba Modelos (TELAS §3.26). */
export const MESSAGE_GROUP_ORDER = ["Cliente", "Equipe", "Resumos", "Integrações"] as const;

/** Objetivos de "Redigir com IA" (IA-03 / MSG-12). */
export const AI_DRAFT_GOALS: { id: string; label: string }[] = [
    { id: "avisar_atraso", label: "Avisar atraso" },
    { id: "explicar_orcamento", label: "Explicar o orçamento" },
    { id: "pedir_autorizacao_item", label: "Pedir autorização de item" },
    { id: "cobrar_com_delicadeza", label: "Cobrar com delicadeza" },
    { id: "agradecer", label: "Agradecer" },
    { id: "confirmar_agendamento", label: "Confirmar agendamento" },
    { id: "livre", label: "Outro (escrevo o objetivo)" },
];

/** Dedupe em minutos → texto curto para a tabela de regras. */
export function dedupeLabel(minutos: number | null): string {
    if (minutos === null) return "1× por item";
    if (minutos === 0) return "Sem dedupe";
    if (minutos < 60) return `${minutos} min`;
    if (minutos < 1440) return `${Math.round(minutos / 60)} h`;
    const dias = Math.round(minutos / 1440);
    return dias === 1 ? "1 dia" : `${dias} dias`;
}
