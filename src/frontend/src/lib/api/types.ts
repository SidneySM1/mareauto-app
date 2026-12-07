// Tipos compartilhados da API (fundação): objetos resumidos de API.md §0, respostas de auth (§1) e
// configurações (§3) e TODOS os enums de DOMINIO.md §7 como union types. Os módulos acrescentam os
// tipos próprios em lib/api/<modulo>.ts e importam daqui o que é comum (ClienteResumo, OsResumo…).

// ── Enums (DOMINIO §7) ─────────────────────────────────────────────────────
export const USER_ROLES = ["Owner", "Manager", "Receptionist", "Sales", "Mechanic", "MechanicAssistant", "Finance", "Stock"] as const;
export type UserRole = (typeof USER_ROLES)[number];

export const SERVICE_ORDER_STATUSES = [
    "Contact",
    "Scheduled",
    "CheckedIn",
    "Diagnosing",
    "QuoteSent",
    "Approved",
    "InProgress",
    "WaitingParts",
    "Ready",
    "Delivered",
    "Cancelled",
] as const;
export type ServiceOrderStatus = (typeof SERVICE_ORDER_STATUSES)[number];
/** Os 9 status "abertos" (colunas do kanban); Delivered e Cancelled ficam na aba Fechadas. */
export const OPEN_SERVICE_ORDER_STATUSES: readonly ServiceOrderStatus[] = SERVICE_ORDER_STATUSES.filter((s) => s !== "Delivered" && s !== "Cancelled");
/** "Carros no pátio" = CheckedIn…Ready (REQUISITOS OS-06). */
export const YARD_SERVICE_ORDER_STATUSES: readonly ServiceOrderStatus[] = [
    "CheckedIn",
    "Diagnosing",
    "QuoteSent",
    "Approved",
    "InProgress",
    "WaitingParts",
    "Ready",
];

export type ServiceOrderOrigin = "WalkIn" | "Appointment" | "Radar" | "Portal" | "Warranty";
export type ServiceOrderPriority = "Normal" | "High" | "Urgent";
export type PaymentStatus = "Pending" | "Partial" | "Paid" | "Later" | "NotApplicable";
export type FiscalDocumentType = "None" | "NFSe" | "NFe" | "Cupom";
export type NoteVisibility = "Internal" | "Customer";

export type CustomerType = "Individual" | "Company";
export type PreferredChannel = "WhatsApp" | "Phone" | "Email" | "None";
export type ConsentChannel = "WhatsApp" | "Email";
export type ConsentPurpose = "Transactional" | "Marketing";
export type ConsentSource = "Registration" | "CheckIn" | "PublicLink" | "Reception" | "Import" | "Inbound";

export type PlateFormat = "Mercosul" | "Old" | "Foreign" | "None";
export type VehicleCategory = "Car" | "Pickup" | "Suv" | "Motorcycle" | "LightUtility" | "Van";
export type FuelType = "Gasoline" | "Ethanol" | "Flex" | "Diesel" | "Cng" | "Hybrid" | "Electric" | "Other";
export type Transmission = "Manual" | "Automatic" | "Cvt" | "Automated";
export type VehicleStatus = "Active" | "Sold" | "Wrecked" | "Inactive";
export type MileageSource = "CheckIn" | "Delivery" | "Manual" | "Customer" | "Import" | "Radar";

export type PriceType = "Fixed" | "Hourly";

export type QuoteStatus = "Draft" | "Sent" | "PartiallyApproved" | "Approved" | "Rejected" | "Expired" | "Superseded";
export type QuoteRejectionReason = "TooExpensive" | "WillThink" | "Elsewhere" | "Other";
export type QuoteItemType = "Labor" | "Part" | "Fee" | "Discount" | "ThirdParty";
export type QuoteItemSource = "Manual" | "Kit" | "Radar" | "Ai" | "Checklist" | "Warranty";
export const URGENCIES = ["Safety", "Recommended", "Optional"] as const;
export type Urgency = (typeof URGENCIES)[number];
export type ApprovalStatus = "Pending" | "Approved" | "Rejected" | "Deferred";
export type PartSourcing = "Stock" | "Purchase" | "CustomerSupplied";
export type ExecutionStatus = "NotStarted" | "InProgress" | "Blocked" | "Done" | "Skipped";
export type BlockReason = "Part" | "ThirdParty" | "Approval";
export type DecisionChannel = "PublicLink" | "Counter" | "WhatsApp" | "Phone" | "InPerson";

export type AcceptanceKind = "CheckIn" | "QuoteApproval" | "Delivery";
export type AcceptanceMethod = "ScreenSignature" | "PublicLink" | "ManualEvidence" | "ThirdParty" | "Refused";

export type ContactChannel = "Phone" | "WhatsApp" | "InPerson";
export type ContactResult = "NoAnswer" | "WillThink" | "WantsSchedule" | "NotInterested" | "Other";

export type DamageType = "Scratch" | "Dent" | "Crack" | "Paint" | "Missing" | "Wear";
export type DamageSeverity = "Light" | "Medium" | "Severe";

export type AttachmentKind = "Photo" | "Video" | "Document" | "Signature" | "ApprovalEvidence" | "Invoice" | "Other";
export type AttachmentStage = "CheckIn" | "Diagnosis" | "Execution" | "Delivery" | "Other";

/**
 * Posição da foto de entrada. Os quatro primeiros são os CANTOS, em três quartos, e são os que o
 * wizard sugere: quatro fotos de canto cobrem os quatro lados E as duas pontas do carro, enquanto
 * quatro fotos retas deixam justamente os cantos de fora — onde mora a maior parte dos amassados de
 * estacionamento e das discussões de "isso já estava assim".
 *
 * As retas (`Front`…`Right`) seguem válidas: há fotos gravadas com elas, e às vezes alguém quer o
 * detalhe reto de um lado.
 */
export type PhotoSlot = "FrontLeft" | "FrontRight" | "RearRight" | "RearLeft" | "Dashboard" | "Front" | "Rear" | "Left" | "Right" | "Damage" | "Other";
export type UploadStatus = "Pending" | "Uploaded" | "Failed";

export type WorkLogType = "Diagnosis" | "Work" | "Rework";
export type WorkLogSource = "Timer" | "Manual";
export type PauseReason = "WaitingPart" | "WaitingApproval" | "Break" | "OtherJob" | "Other";

export type PartRequestUrgency = "Normal" | "Blocking";
export type PartRequestStatus = "Requested" | "Picked" | "Delivered" | "Cancelled";

export type ChecklistKind = "CheckIn" | "Inspection";
export type ChecklistState = "Ok" | "Attention" | "Replace" | "Missing" | "NotChecked";

export type BayType = "Lift" | "Pit" | "Alignment" | "Floor" | "Outdoor" | "Bodyshop";
export type AppointmentStatus = "Scheduled" | "Confirmed" | "Arrived" | "NoShow" | "Cancelled";
export type AppointmentSource = "Phone" | "WhatsApp" | "WalkIn" | "Radar" | "Portal";

export type MaintenanceCriticality = "Safety" | "Engine" | "Comfort";
export type PlanStatus = "Ok" | "DueSoon" | "Overdue" | "NoRecord";
export type LastSource = "ServiceOrder" | "Declared" | "Unknown";
export type RecordSource = "ServiceOrder" | "Declared" | "Imported" | "Radar";
export type ScheduleSource = "Table" | "Ai";

export type WarrantyStatus = "Active" | "Expired" | "Claimed" | "Void";

export type ReminderType =
    | "MaintenanceDue"
    | "PostDeliveryFollowUp"
    | "QuoteFollowUp"
    | "WarrantyExpiring"
    | "Birthday"
    | "AppointmentReminder"
    | "ReadyNotCollected"
    | "MileageUpdate"
    | "ContactFollowUp"
    | "Custom";
export type ReminderChannel = "WhatsApp" | "InApp" | "Both";
export type ReminderStatus = "Pending" | "Sent" | "Done" | "Cancelled" | "Snoozed";

export const RADAR_PRIORITIES = ["Critical", "High", "Medium", "Low"] as const;
export type RadarPriority = (typeof RADAR_PRIORITIES)[number];
export type RadarSuggestionStatus = "Queued" | "Matched" | "Snoozed" | "NotApplicable" | "Expired";
export type NotApplicableReason = "DoneElsewhere" | "VehicleSold" | "WrongData" | "CustomerDeclined" | "Other";

export type NotificationChannel = "InApp" | "WhatsAppCustomer" | "WhatsAppTeam" | "WhatsAppGroup" | "Email";
export type WindowKind = "Customer" | "Team" | "None";
export type NotificationSeverity = "Info" | "Warning" | "Critical";
export type TemplateChannel = "WhatsApp" | "InApp" | "Email";
export type Audience = "Customer" | "Team";

export type OutboxChannel = "WhatsAppText" | "WhatsAppMedia" | "Email";
export type OutboxStatus = "Pending" | "Sending" | "Sent" | "Retry" | "Failed" | "Cancelled" | "Suppressed";
export type SuppressedReason = "OptOut" | "NoConsent" | "Dedupe" | "Limit" | "Coalesced" | "Cancelled";

export type IntegrationStatus = "Unknown" | "Ok" | "Error";
export type AiUseCase = "Radar" | "RadarRegenerate" | "Diagnosis" | "QuoteSuggest" | "MessageDraft" | "SurveyClassify" | "MaintenanceSchedule" | "Test";
export type AiCallStatus = "Ok" | "Error" | "Fallback";

export type StockMovementType = "In" | "Out" | "Adjustment" | "Reservation" | "ReservationRelease" | "Return";
export type PurchaseOrderStatus = "Draft" | "Sent" | "PartiallyReceived" | "Received" | "Cancelled";

export type PaymentKind = "Advance" | "Settlement" | "Refund";
export type PaymentMethod = "Pix" | "Cash" | "Debit" | "Credit" | "Transfer" | "Boleto" | "Check" | "Other";
export type PaymentRecordStatus = "Paid" | "Refunded" | "Cancelled";

/** Quem gera o PIX da oficina (INTEGRACOES §7). `Static` = BR Code nosso, baixa manual. */
export type PaymentProvider = "Static" | "Asaas" | "Stripe";

/** Situação da COBRANÇA emitida — não confundir com a do recebimento (`PaymentRecordStatus`). */
export type PaymentChargeStatus = "Pending" | "Paid" | "Expired" | "Cancelled" | "Failed";
export type ReceivableStatus = "Pending" | "Paid" | "Overdue" | "Cancelled";
export type CommissionStatus = "Pending" | "Approved" | "Paid";

// ── Objetos resumidos (API §0) ─────────────────────────────────────────────
/**
 * O selo de nível do cliente como CADA MÓDULO o entrega embutido no próprio DTO (API §25): card do
 * cliente, lista e cabeçalho da OS, cartão do Radar e resultado da busca global. Nenhuma lista busca
 * nível por linha — seria N+1 no celular da recepção.
 *
 * Degrau e Cliente+ são coisas DIFERENTES e convivem no mesmo cliente (NIVEIS §2.5), por isso são
 * dois campos. Quem renderiza é `SelosDoCliente` (`components/features/niveis/selo-de-nivel.tsx`),
 * que devolve nada sozinho quando não há degrau nem marca — a tela não precisa de `{selo && …}`.
 *
 * Opcional porque com o módulo de níveis DESLIGADO o campo vem `null` e nenhuma tela muda. Mesma
 * forma de `SeloDoCliente` em `lib/api/niveis.ts` (lá a resposta é do próprio módulo).
 */
export interface SeloDeNivel {
    degrau: { nome: string; cor: string | null; ordem: number } | null;
    vip: boolean;
    /** Nome que a oficina deu à marca ("Cliente+", "Parceiro"); null sem marca. */
    vipNome?: string | null;
    vipCor?: string | null;
}

export interface ClienteResumo {
    id: string;
    nome: string;
    /** E.164 sem "+" (ex.: "5585999990000"); vem completo só para quem tem `clientes.telefone_completo`. */
    telefone: string | null;
    telefoneMascarado: string | null;
    temWhatsApp: boolean;
    tipo: CustomerType;
    /** Nível do cliente, embutido (API §25). Ausente/`null` = sem selo ou módulo desligado. */
    selo?: SeloDeNivel | null;
}

export interface VeiculoResumo {
    id: string;
    /** Normalizada, sem hífen (ex.: "ABC1D23"); null quando `formatoPlaca` = None. */
    placa: string | null;
    placaFormatada: string | null;
    formatoPlaca: PlateFormat;
    marca: string;
    modelo: string;
    /** `ModelFamily` (nome curto, ex.: "Civic"). */
    familia: string;
    anoModelo: number | null;
    cor: string | null;
    kmAtual: number | null;
    /** Rota anônima do backend (`/api/vehicles/preview/imagem?…`); funciona em `<img src>` dentro e fora do login. */
    imagemUrl: string | null;
    /** `/api/vehicles/brands/{brand}/logo` (nunca 404). */
    logoUrl: string | null;
    categoria?: VehicleCategory;
}

export interface UsuarioResumo {
    id: string;
    nome: string;
    papel: UserRole;
    avatarUrl: string | null;
    /** Cor na agenda (`#RRGGBB`). */
    cor: string | null;
}

export interface OsResumo {
    id: string;
    numero: number;
    status: ServiceOrderStatus;
    statusRotulo: string;
    origem: ServiceOrderOrigin;
    cliente: ClienteResumo;
    veiculo: VeiculoResumo;
    mecanico: UsuarioResumo | null;
    /** ISO UTC. */
    prazo: string | null;
    atrasada: boolean;
    clienteAguardando: boolean;
    total: number;
    temOrcamentoPendente: boolean;
    atualizadoEm: string;
    prioridade?: ServiceOrderPriority;
}

// ── Auth (API §1) ──────────────────────────────────────────────────────────
export interface LoginUsuario {
    id: string;
    nome: string;
    email: string;
    papel: UserRole;
    tenantId: string;
    oficina: string;
}

export interface LoginResponse {
    accessToken: string;
    /** Segundos. */
    expiresIn: number;
    refreshToken: string;
    usuario: LoginUsuario;
}

export interface TenantResumo {
    id: string;
    nome: string;
    timezone: string;
    logoUrl: string | null;
    telefone: string | null;
}

/** Flags de módulo entregues pelo `/me` e por `GET /api/configuracoes` (mesmas chaves do PUT …/modulos). */
export interface ModulosFlags {
    estoque: boolean;
    financeiro: boolean;
    comissao: boolean;
    pesquisa: boolean;
    radar: boolean;
    filiais: boolean;
    /** Módulo `niveis` (NIVEIS.md). `niveis` é a chave geral; as outras duas escolhem os lados. */
    niveis: boolean;
    niveisCliente: boolean;
    niveisEquipe: boolean;
}

export type MeUsuario = UsuarioResumo & { email?: string | null };

export interface MeResponse {
    usuario: MeUsuario;
    tenant: TenantResumo;
    modulos: ModulosFlags;
    /** Permissões efetivas calculadas pelo backend (chaves de REQUISITOS §3). */
    permissoes: string[];
    /** Parâmetros resumidos, quando o backend os incluir; o conjunto completo vem de GET /api/configuracoes. */
    parametros?: Partial<TenantParametros>;
}

export interface ConviteInfo {
    oficina: string;
    papel: UserRole;
    nome: string;
    email?: string;
    expiraEm?: string;
}

// ── Configurações (API §3, DOMINIO §2.2) ───────────────────────────────────
export interface OficinaConfig {
    nome: string;
    nomeFantasia: string | null;
    cnpj: string | null;
    telefone: string | null;
    email: string | null;
    logoUrl: string | null;
    timezone: string;
    slug?: string;
    endereco?: {
        logradouro?: string | null;
        numero?: string | null;
        complemento?: string | null;
        bairro?: string | null;
        cidade?: string | null;
        uf?: string | null;
        cep?: string | null;
    } | null;
}

/** Parâmetros de `TenantSettings` em camelCase (DOMINIO §2.2), menos as flags de módulo (que ficam em `modulos`). */
export interface TenantParametros {
    quoteValidityDays: number;
    quoteReminderHours: number | null;
    defaultWarrantyDays: number;
    defaultWarrantyKm: number;
    requireCheckInPhotos: boolean;
    minCheckInPhotos: number;
    requireFullCheckIn: boolean;
    requireChecklistOnReady: boolean;
    requireAfterPhotoOnReady: boolean;
    readyNotCollectedWhatsAppHours: number;
    defaultDailyKm: number;
    maintenanceDueSoonDays: number;
    maintenanceDueSoonKm: number;
    maintenanceReminderDaysBefore: number;
    sendWindowStart: string;
    sendWindowEnd: string;
    reactiveWindowEnd: string;
    teamWindowStart: string;
    teamWindowEnd: string;
    marketingMaxPerCustomerPerWeek: number;
    mechanicCanSendQuote: boolean;
    mechanicCanDeliver: boolean;
    mechanicSeesCustomerPhone: boolean;
    radarDailyLimit: number;
    radarBatchHour: string;
    radarSuggestionTtlDays: number;
    radarVehicleCooldownDays: number;
    radarCustomerCooldownDays: number;
    radarReentryAfterExpireDays: number;
    radarDefaultQueueRole: Extract<UserRole, "Receptionist" | "Sales">;
    radarContactNoReplyHours: number;
    radarContactAutoCancelDays: number;
    googleReviewUrl: string | null;
    defaultHourlyRate: number;
    maxDiscountPercentWithoutApproval: number;
    depositPercentForParts: number;
    staleOsHours: number;
    dailySummaryEnabled: boolean;
    dailySummaryHour: number;
    weeklySummaryEnabled: boolean;
    promisedAtOverdueGraceMinutes: number;
    surveyDelayHours: number;
    followUpDelayDays: number;
}

/** Padrões de DOMINIO §2.2 — usados pelo useSettings antes de GET /api/configuracoes responder. */
export const DEFAULT_PARAMETROS: TenantParametros = {
    quoteValidityDays: 7,
    quoteReminderHours: 24,
    defaultWarrantyDays: 90,
    defaultWarrantyKm: 5000,
    requireCheckInPhotos: false,
    minCheckInPhotos: 4,
    requireFullCheckIn: false,
    requireChecklistOnReady: false,
    requireAfterPhotoOnReady: false,
    readyNotCollectedWhatsAppHours: 48,
    defaultDailyKm: 40,
    maintenanceDueSoonDays: 30,
    maintenanceDueSoonKm: 1000,
    maintenanceReminderDaysBefore: 15,
    sendWindowStart: "08:00",
    sendWindowEnd: "20:00",
    reactiveWindowEnd: "22:00",
    teamWindowStart: "07:00",
    teamWindowEnd: "21:00",
    marketingMaxPerCustomerPerWeek: 3,
    mechanicCanSendQuote: true,
    mechanicCanDeliver: false,
    mechanicSeesCustomerPhone: true,
    radarDailyLimit: 30,
    radarBatchHour: "03:00",
    radarSuggestionTtlDays: 7,
    radarVehicleCooldownDays: 30,
    radarCustomerCooldownDays: 15,
    radarReentryAfterExpireDays: 14,
    radarDefaultQueueRole: "Receptionist",
    radarContactNoReplyHours: 72,
    radarContactAutoCancelDays: 30,
    googleReviewUrl: null,
    defaultHourlyRate: 120,
    maxDiscountPercentWithoutApproval: 10,
    depositPercentForParts: 0,
    staleOsHours: 48,
    dailySummaryEnabled: true,
    dailySummaryHour: 19,
    weeklySummaryEnabled: false,
    promisedAtOverdueGraceMinutes: 30,
    surveyDelayHours: 24,
    followUpDelayDays: 3,
};

export const DEFAULT_MODULOS: ModulosFlags = {
    estoque: false,
    financeiro: false,
    comissao: false,
    pesquisa: true,
    radar: true,
    filiais: false,
    niveis: false,
    niveisCliente: true,
    niveisEquipe: true,
};

export interface TermosConfig {
    termoCheckIn: string;
    termoEntrega: string;
}

/** `GET /api/configuracoes` (API §3): tudo em uma chamada, leitura liberada a todos. */
export interface ConfiguracoesResponse {
    oficina: OficinaConfig;
    modulos: ModulosFlags;
    parametros: TenantParametros;
    termos: TermosConfig;
    chipsQueixa: string[];
}

// ── Arquivos (API §23) ─────────────────────────────────────────────────────
export interface ArquivoUpload {
    id: string;
    url: string;
    contentType: string;
    sizeBytes: number;
}
