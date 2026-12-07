// Rótulos pt-BR do módulo agenda (DOMINIO §7), espelhando `MareAuto.API.Common.Rotulos.Agenda`.
// O INTEGRADOR re-exporta este arquivo em `src/lib/labels.ts`.
import type { BadgeColors } from "@/components/base/badges/badge-types";
import type { AppointmentSource, AppointmentStatus, BayType } from "@/lib/api/types";

export const APPOINTMENT_STATUS_LABELS: Record<AppointmentStatus, string> = {
    Scheduled: "Marcado",
    Confirmed: "Confirmado",
    Arrived: "Chegou",
    NoShow: "Não compareceu",
    Cancelled: "Cancelado",
};

/** Cor do Badge por situação: azul = marcado, verde = confirmado, laranja = faltou. */
export const APPOINTMENT_STATUS_COLORS: Record<AppointmentStatus, BadgeColors> = {
    Scheduled: "blue",
    Confirmed: "success",
    Arrived: "brand",
    NoShow: "warning",
    Cancelled: "gray",
};

export const APPOINTMENT_SOURCE_LABELS: Record<AppointmentSource, string> = {
    Phone: "Telefone",
    WhatsApp: "WhatsApp",
    WalkIn: "Balcão",
    Radar: "Radar",
    Portal: "Portal do cliente",
};

export const BAY_TYPE_LABELS: Record<BayType, string> = {
    Lift: "Rampa",
    Pit: "Vala",
    Alignment: "Alinhamento",
    Floor: "Chão",
    Outdoor: "Pátio",
    Bodyshop: "Funilaria",
};

/** 0 = domingo … 6 = sábado (como `WorkingHours.DayOfWeek` no backend). */
export const WEEKDAY_LABELS = ["Domingo", "Segunda", "Terça", "Quarta", "Quinta", "Sexta", "Sábado"] as const;

export const WEEKDAY_SHORT_LABELS = ["Dom", "Seg", "Ter", "Qua", "Qui", "Sex", "Sáb"] as const;

/** Motivos de cancelamento/no-show de T08 (DOMINIO §3). */
export const APPOINTMENT_CANCEL_REASONS = [
    { id: "no_show", label: "Não compareceu" },
    { id: "cliente_desistiu", label: "Cliente desistiu" },
    { id: "outro", label: "Outro" },
] as const;

export const appointmentStatusLabel = (status: AppointmentStatus) => APPOINTMENT_STATUS_LABELS[status] ?? status;
export const appointmentStatusColor = (status: AppointmentStatus): BadgeColors => APPOINTMENT_STATUS_COLORS[status] ?? "gray";
export const appointmentSourceLabel = (source: AppointmentSource) => APPOINTMENT_SOURCE_LABELS[source] ?? source;
export const bayTypeLabel = (type: BayType) => BAY_TYPE_LABELS[type] ?? type;
export const weekdayLabel = (day: number) => WEEKDAY_LABELS[day] ?? `Dia ${day}`;
export const weekdayShortLabel = (day: number) => WEEKDAY_SHORT_LABELS[day] ?? `${day}`;

/** "1h30" / "45 min" — a duração como a recepção fala. */
export function durationLabel(minutes: number): string {
    if (minutes < 60) return `${minutes} min`;
    const horas = Math.floor(minutes / 60);
    const resto = minutes % 60;
    return resto === 0 ? `${horas}h` : `${horas}h${String(resto).padStart(2, "0")}`;
}

/** "08/12" para o chip do dia; "08/12/2026" quando precisa do ano. */
export function dateLabel(iso: string, withYear = false): string {
    const [ano, mes, dia] = iso.split("-");
    if (!ano || !mes || !dia) return iso;
    return withYear ? `${dia}/${mes}/${ano}` : `${dia}/${mes}`;
}

/** "Terça, 08/12" — cabeçalho da coluna do dia e título da lista no celular. */
export function longDateLabel(iso: string): string {
    const [ano, mes, dia] = iso.split("-").map(Number);
    if (!ano || !mes || !dia) return iso;
    const data = new Date(ano, mes - 1, dia);
    return `${weekdayLabel(data.getDay())}, ${String(dia).padStart(2, "0")}/${String(mes).padStart(2, "0")}`;
}

/** "seg a sex, 08:00 às 18:00" a partir do horário de um dia; "Fechado" quando for o caso. */
export function workingHoursLabel(abre: string | null, fecha: string | null, fechado: boolean): string {
    if (fechado || !abre || !fecha) return "Fechado";
    return `${abre} às ${fecha}`;
}

// ── Link público de agendamento (AGE-06) ──────────────────────────────────

/** Opções de antecedência mínima. 0 = "pode agendar para já", que é o caso do lava-rápido. */
export const BOOKING_LEAD_HOURS = [
    { id: "0", label: "Sem mínimo" },
    { id: "1", label: "1 hora" },
    { id: "2", label: "2 horas" },
    { id: "4", label: "4 horas" },
    { id: "12", label: "12 horas" },
    { id: "24", label: "1 dia" },
    { id: "48", label: "2 dias" },
] as const;

export const BOOKING_WINDOW_DAYS = [
    { id: "7", label: "7 dias" },
    { id: "15", label: "15 dias" },
    { id: "30", label: "30 dias" },
    { id: "60", label: "60 dias" },
    { id: "90", label: "90 dias" },
] as const;

/** Tamanho do encaixe oferecido no link; é também o passo da grade de horários da página. */
export const BOOKING_SLOT_MINUTES = [
    { id: "30", label: "30 minutos" },
    { id: "60", label: "1 hora" },
    { id: "90", label: "1h30" },
    { id: "120", label: "2 horas" },
    { id: "240", label: "4 horas" },
] as const;

/** "08:00 às 12:00 e 13:00 às 18:00" — o horário do dia como o cliente lê na página pública. */
export function publicHoursLabel(h: {
    abre: string | null;
    fecha: string | null;
    almocoInicio: string | null;
    almocoFim: string | null;
    fechado: boolean;
}): string {
    if (h.fechado || !h.abre || !h.fecha) return "Fechado";
    if (h.almocoInicio && h.almocoFim) return `${h.abre} às ${h.almocoInicio} e ${h.almocoFim} às ${h.fecha}`;
    return `${h.abre} às ${h.fecha}`;
}
