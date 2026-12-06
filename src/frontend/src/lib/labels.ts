// Rótulos pt-BR globais (CONTEXTO §6 e NF-07): status da OS, papéis, módulos, urgência, prioridade do Radar.
// Cada módulo tem os seus em `src/lib/labels/<modulo>.ts`; o INTEGRADOR re-exporta aqui.
import type { ModulosFlags, RadarPriority, ServiceOrderOrigin, ServiceOrderPriority, ServiceOrderStatus, Urgency, UserRole } from "@/lib/api/types";

export const SERVICE_ORDER_STATUS_LABELS: Record<ServiceOrderStatus, string> = {
    Contact: "Contato",
    Scheduled: "Agendado",
    CheckedIn: "Recebido",
    Diagnosing: "Em diagnóstico",
    QuoteSent: "Orçamento enviado",
    Approved: "Aprovado",
    InProgress: "Em execução",
    WaitingParts: "Aguardando peças",
    Ready: "Pronto",
    Delivered: "Entregue",
    Cancelled: "Cancelado",
};

/** Cor semântica por status (para badges/colunas): mapeia para as cores do `Badge` da Untitled UI. */
export const SERVICE_ORDER_STATUS_COLORS: Record<
    ServiceOrderStatus,
    "gray" | "brand" | "warning" | "success" | "error" | "blue" | "indigo" | "orange" | "purple"
> = {
    Contact: "gray",
    Scheduled: "blue",
    CheckedIn: "brand",
    Diagnosing: "indigo",
    QuoteSent: "warning",
    Approved: "purple",
    InProgress: "brand",
    WaitingParts: "orange",
    Ready: "success",
    Delivered: "gray",
    Cancelled: "error",
};

export const USER_ROLE_LABELS: Record<UserRole, string> = {
    Owner: "Dono",
    Manager: "Gerente",
    Receptionist: "Recepção",
    Sales: "Comercial",
    Mechanic: "Mecânico",
    MechanicAssistant: "Auxiliar",
    Finance: "Financeiro",
    Stock: "Estoquista",
};

export const MODULE_LABELS: Record<keyof ModulosFlags, string> = {
    estoque: "Estoque",
    financeiro: "Financeiro",
    comissao: "Comissão",
    pesquisa: "Satisfação",
    radar: "Radar",
    filiais: "Filiais",
};

export const URGENCY_LABELS: Record<Urgency, string> = {
    Safety: "Segurança",
    Recommended: "Recomendado",
    Optional: "Pode esperar",
};

export const RADAR_PRIORITY_LABELS: Record<RadarPriority, string> = {
    Critical: "Crítica",
    High: "Alta",
    Medium: "Média",
    Low: "Baixa",
};

export const SERVICE_ORDER_ORIGIN_LABELS: Record<ServiceOrderOrigin, string> = {
    WalkIn: "Balcão",
    Appointment: "Agendamento",
    Radar: "Radar",
    Portal: "Portal",
    Warranty: "Garantia",
};

export const SERVICE_ORDER_PRIORITY_LABELS: Record<ServiceOrderPriority, string> = {
    Normal: "Normal",
    High: "Alta",
    Urgent: "Urgente",
};

export const statusLabel = (status: ServiceOrderStatus) => SERVICE_ORDER_STATUS_LABELS[status] ?? status;
export const roleLabel = (role: UserRole) => USER_ROLE_LABELS[role] ?? role;
export const moduleLabel = (module: keyof ModulosFlags) => MODULE_LABELS[module] ?? module;
export const urgencyLabel = (urgency: Urgency) => URGENCY_LABELS[urgency] ?? urgency;
export const radarPriorityLabel = (priority: RadarPriority) => RADAR_PRIORITY_LABELS[priority] ?? priority;

/** Número da OS como a interface mostra (FUN-06). */
export const osNumero = (numero: number) => `#${numero}`;

// MÓDULOS: o integrador re-exporta os rótulos de cada módulo abaixo (ex.: `export * from "./labels/clientes";`).
