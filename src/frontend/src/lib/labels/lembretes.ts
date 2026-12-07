// Rótulos pt-BR do módulo lembretes, espelhando `MareAuto.API.Common.Rotulos.Lembretes`.
// O integrador re-exporta em `src/lib/labels.ts` (que é só barril).
//
// A API já devolve `tipoRotulo`, `statusRotulo`, `canalRotulo` e `vencimentoRotulo` prontos. Estes
// mapas existem porque a TELA monta coisas que não vêm de uma linha da API: os chips da fila, as
// cores dos selos, os textos de estado vazio e o formulário de "+ Lembrete" (que escolhe um canal
// antes de existir qualquer lembrete).
//
// Nada aqui se chama SUPPRESSED_REASON_LABELS: esse mapa é do módulo `mensagens` e serve. Importar
// o dele seria dependência cruzada entre módulos; a tela usa `motivoSupressaoRotulo`, que vem pronto.
import type { ReminderChannel, ReminderStatus, ReminderType } from "@/lib/api/types";

export const REMINDER_TYPE_LABELS: Record<ReminderType, string> = {
    MaintenanceDue: "Manutenção preventiva",
    PostDeliveryFollowUp: "Retorno pós-entrega",
    QuoteFollowUp: "Orçamento sem resposta",
    WarrantyExpiring: "Garantia vencendo",
    Birthday: "Aniversário",
    AppointmentReminder: "Agendamento amanhã",
    ReadyNotCollected: "Pronto e não retirado",
    MileageUpdate: "Km sem atualização",
    ContactFollowUp: "Contato sem resposta",
    Custom: "Lembrete manual",
};

/** Rótulo curto para o chip (a barra de filtro não cabe "Retorno pós-entrega" dez vezes). */
export const REMINDER_TYPE_CHIPS: Record<ReminderType, string> = {
    MaintenanceDue: "Preventiva",
    PostDeliveryFollowUp: "Pós-entrega",
    QuoteFollowUp: "Orçamento",
    WarrantyExpiring: "Garantia",
    Birthday: "Aniversário",
    AppointmentReminder: "Agendamento",
    ReadyNotCollected: "Não retirado",
    MileageUpdate: "Km",
    ContactFollowUp: "Sem resposta",
    Custom: "Manual",
};

export const REMINDER_STATUS_LABELS: Record<ReminderStatus, string> = {
    Pending: "Na fila",
    Sent: "Enviado",
    Done: "Concluído",
    Cancelled: "Cancelado",
    Snoozed: "Adiado",
};

/** Cor do selo por situação (tokens do Badge; nunca cor literal). */
export const REMINDER_STATUS_COLORS: Record<ReminderStatus, "gray" | "brand" | "success" | "warning" | "error"> = {
    Pending: "brand",
    Sent: "success",
    Done: "gray",
    Cancelled: "error",
    Snoozed: "warning",
};

export const REMINDER_CHANNEL_LABELS: Record<ReminderChannel, string> = {
    WhatsApp: "WhatsApp do cliente",
    InApp: "Só tarefa interna",
    Both: "WhatsApp e tarefa interna",
};

/** Opções do "+ Lembrete" — a ordem é a frequência de uso no balcão. */
export const REMINDER_CHANNEL_OPTIONS: { id: ReminderChannel; label: string; supportingText: string }[] = [
    { id: "WhatsApp", label: "WhatsApp do cliente", supportingText: "o cliente recebe a mensagem" },
    { id: "InApp", label: "Só tarefa interna", supportingText: "fica na fila, nada é enviado" },
    { id: "Both", label: "WhatsApp e tarefa interna", supportingText: "mensagem e lembrete para a equipe" },
];

/** Tipos que a tela oferece como chip, na ordem em que a oficina trabalha a fila. */
export const REMINDER_TYPE_ORDER: ReminderType[] = [
    "MaintenanceDue",
    "WarrantyExpiring",
    "AppointmentReminder",
    "PostDeliveryFollowUp",
    "Birthday",
    "Custom",
    "MileageUpdate",
    "QuoteFollowUp",
    "ReadyNotCollected",
    "ContactFollowUp",
];

/** Abas de data da fila (TELAS §3.22). "Hoje" inclui o atrasado, de propósito. */
export const ABAS_DE_LEMBRETE = [
    { id: "hoje", label: "Hoje" },
    { id: "atrasados", label: "Atrasados" },
    { id: "semana", label: "Próximos 7 dias" },
    { id: "todos", label: "Histórico" },
] as const;

export type AbaDeLembrete = (typeof ABAS_DE_LEMBRETE)[number]["id"];

/**
 * Chips de SITUAÇÃO do histórico. Só a aba "Histórico" os mostra: nas abas de fila o estado é
 * implícito (na fila = `Pending` + `Snoozed`), e repetir o filtro ali só daria combinações vazias
 * ("Hoje" + "Concluído" nunca tem nada, porque concluir tira o lembrete da fila).
 */
export const SITUACOES_DO_HISTORICO: { id: ReminderStatus; label: string }[] = [
    { id: "Pending", label: "Na fila" },
    { id: "Sent", label: "Enviados" },
    { id: "Done", label: "Concluídos" },
    { id: "Snoozed", label: "Adiados" },
    { id: "Cancelled", label: "Cancelados" },
];

export const reminderTypeLabel = (tipo: ReminderType) => REMINDER_TYPE_LABELS[tipo] ?? tipo;
export const reminderStatusLabel = (status: ReminderStatus) => REMINDER_STATUS_LABELS[status] ?? status;
export const reminderChannelLabel = (canal: ReminderChannel) => REMINDER_CHANNEL_LABELS[canal] ?? canal;

/** "hoje", "amanhã", "atrasado 3 dias" — o mesmo texto do back (`Rotulos.VencimentoDoLembrete`). */
export function vencimentoDeLembrete(diasAteVencer: number | null | undefined): string {
    if (diasAteVencer === null || diasAteVencer === undefined) return "sem data";
    if (diasAteVencer === 0) return "hoje";
    if (diasAteVencer === 1) return "amanhã";
    if (diasAteVencer > 1) return `em ${diasAteVencer} dias`;
    if (diasAteVencer === -1) return "atrasado 1 dia";
    return `atrasado ${-diasAteVencer} dias`;
}

/** Urgência para a cor do texto: atrasado é aviso, futuro é neutro. */
export function tomDoVencimentoDeLembrete(diasAteVencer: number | null | undefined): "default" | "warning" | "muted" {
    if (diasAteVencer === null || diasAteVencer === undefined) return "muted";
    if (diasAteVencer < 0) return "warning";
    return diasAteVencer === 0 ? "default" : "muted";
}

/** Data e hora de um ISO UTC no fuso de quem olha ("07/12/2026 09:00"); "—" quando não há. */
export function dataHoraDeLembrete(iso: string | null | undefined): string {
    if (!iso) return "—";
    const data = new Date(iso);
    if (Number.isNaN(data.getTime())) return "—";
    return data.toLocaleString("pt-BR", { day: "2-digit", month: "2-digit", year: "numeric", hour: "2-digit", minute: "2-digit" });
}

/** Só a hora ("09:00") — é o que importa em "sai hoje às 09:00". */
export function horaDeLembrete(iso: string | null | undefined): string {
    if (!iso) return "—";
    const data = new Date(iso);
    if (Number.isNaN(data.getTime())) return "—";
    return data.toLocaleTimeString("pt-BR", { hour: "2-digit", minute: "2-digit" });
}

/** Opções de "Adiar" que a recepção usa de verdade. */
export const DIAS_PARA_ADIAR = [
    { id: "1", label: "Amanhã", dias: 1 },
    { id: "3", label: "Em 3 dias", dias: 3 },
    { id: "7", label: "Em 1 semana", dias: 7 },
    { id: "30", label: "Em 1 mês", dias: 30 },
] as const;

/** Tamanho máximo da mensagem do lembrete manual (`Reminder.Message`). */
export const MAX_MENSAGEM_DE_LEMBRETE = 1000;

/** Teto de um envio em lote (`ReminderService.MaximoPorLote`). */
export const MAX_LEMBRETES_POR_LOTE = 100;
