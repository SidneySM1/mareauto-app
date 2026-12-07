// Rótulos pt-BR do módulo `os` (CONTEXTO §6; DOMINIO §7). Espelha `Rotulos.Os.cs` no backend.
// O integrador re-exporta daqui em `src/lib/labels.ts` — por isso NADA aqui importa de `@/lib/labels`
// (barril): os rótulos da fundação vêm de `@/lib/labels/base`, senão o ciclo deixa a função indefinida.
import type {
    AcceptanceKind,
    AcceptanceMethod,
    AttachmentKind,
    AttachmentStage,
    ContactChannel,
    ContactResult,
    DamageSeverity,
    DamageType,
    FiscalDocumentType,
    NoteVisibility,
    PaymentStatus,
    PhotoSlot,
    ServiceOrderStatus,
    UploadStatus,
} from "@/lib/api/types";
import { SERVICE_ORDER_STATUS_LABELS } from "@/lib/labels/base";

// ── Fluxo: ordem dos status no stepper ─────────────────────────────────────

/** Caminho feliz que o `StatusStepper` desenha. `WaitingParts` entra como nota do passo atual (TELAS §3.32). */
export const STATUS_STEPPER_FLOW: ServiceOrderStatus[] = ["CheckedIn", "Diagnosing", "QuoteSent", "Approved", "InProgress", "Ready", "Delivered"];

/** Status que não fazem parte do caminho (desenham o stepper em modo "fora do fluxo"). */
export const STATUS_FORA_DO_FLUXO: ServiceOrderStatus[] = ["Contact", "Scheduled", "WaitingParts", "Cancelled"];

/** Rótulo curto, em linguagem de cliente, para a página pública `/p/os/:token`. */
export const STATUS_PUBLICO_LABELS: Record<ServiceOrderStatus, string> = {
    Contact: "Em contato",
    Scheduled: "Agendado",
    CheckedIn: "Carro recebido",
    Diagnosing: "Avaliando o carro",
    QuoteSent: "Orçamento enviado",
    Approved: "Serviço aprovado",
    InProgress: "Em serviço",
    WaitingParts: "Esperando peça",
    Ready: "Pronto para retirar",
    Delivered: "Entregue",
    Cancelled: "Cancelado",
};

/** Uma linha explicando ao cliente o que está acontecendo (página pública). */
export const STATUS_PUBLICO_HINTS: Record<ServiceOrderStatus, string> = {
    Contact: "Vamos falar com você para combinar o atendimento.",
    Scheduled: "Seu horário está reservado. Te esperamos.",
    CheckedIn: "Recebemos seu carro e já vamos avaliar.",
    Diagnosing: "Nossa equipe está verificando o que o carro precisa.",
    QuoteSent: "Você recebeu o orçamento. Dá uma olhada quando puder.",
    Approved: "Tudo aprovado. O serviço entra na fila da oficina.",
    InProgress: "Estamos trabalhando no seu carro agora.",
    WaitingParts: "Estamos aguardando a peça chegar para continuar.",
    Ready: "Seu carro está pronto. Pode vir buscar.",
    Delivered: "Serviço concluído e carro entregue. Obrigado!",
    Cancelled: "Este atendimento foi cancelado.",
};

// ── Enums do módulo ───────────────────────────────────────────────────────

export const NOTE_VISIBILITY_LABELS: Record<NoteVisibility, string> = {
    Internal: "Só a equipe vê",
    Customer: "Cliente também vê",
};

export const DAMAGE_TYPE_LABELS: Record<DamageType, string> = {
    Scratch: "Risco",
    Dent: "Amassado",
    Crack: "Trincado",
    Paint: "Pintura",
    Missing: "Faltando",
    Wear: "Desgaste",
};

export const DAMAGE_SEVERITY_LABELS: Record<DamageSeverity, string> = {
    Light: "Leve",
    Medium: "Média",
    Severe: "Grave",
};

export const DAMAGE_SEVERITY_COLORS: Record<DamageSeverity, "gray" | "warning" | "error"> = {
    Light: "gray",
    Medium: "warning",
    Severe: "error",
};

export const ATTACHMENT_KIND_LABELS: Record<AttachmentKind, string> = {
    Photo: "Foto",
    Video: "Vídeo",
    Document: "Documento",
    Signature: "Assinatura",
    ApprovalEvidence: "Evidência de aprovação",
    Invoice: "Nota fiscal",
    Other: "Outro",
};

export const ATTACHMENT_STAGE_LABELS: Record<AttachmentStage, string> = {
    CheckIn: "Entrada",
    Diagnosis: "Diagnóstico",
    Execution: "Execução",
    Delivery: "Entrega",
    Other: "Outras",
};

/** Ordem das abas de etapa na aba Fotos. */
export const ATTACHMENT_STAGE_ORDER: AttachmentStage[] = ["CheckIn", "Diagnosis", "Execution", "Delivery", "Other"];

export const PHOTO_SLOT_LABELS: Record<PhotoSlot, string> = {
    // Os quatro cantos, no jeito que a recepção fala ("tira a dianteira direita").
    FrontLeft: "Dianteira esq.",
    FrontRight: "Dianteira dir.",
    RearRight: "Traseira dir.",
    RearLeft: "Traseira esq.",
    Dashboard: "Painel com km",
    // Retas: ainda válidas, e usadas por fotos já gravadas.
    Front: "Frente",
    Rear: "Traseira",
    Left: "Lateral esq.",
    Right: "Lateral dir.",
    Damage: "Avaria",
    Other: "Outra",
};

/**
 * Slots-guia do passo 4 da Nova entrada e do check-in (TELAS §3.5): 5 guias + "mais fotos".
 *
 * São os quatro CANTOS em três quartos, mais o painel. Eram as quatro fotos retas (frente, traseira,
 * lateral esquerda, lateral direita) e a mudança é geométrica, não estética: quatro cantos cobrem os
 * quatro lados E as duas pontas, enquanto quatro retas deixam os cantos de fora — onde mora a maior
 * parte dos amassados de estacionamento e das discussões de "isso já estava assim". É o padrão de
 * vistoria de seguradora e de locadora, pelo mesmo motivo.
 *
 * A ORDEM é a volta ao redor do carro, em sentido único: dianteira esquerda → dianteira direita →
 * traseira direita → traseira esquerda. Quem está com o celular na mão anda em volta do carro uma
 * vez, sem voltar atrás — e o painel fica para o fim, que é quando a pessoa entra para ver o km.
 *
 * Nada disso é obrigatório: as fotos de entrada são opcionais por padrão
 * (`RequireCheckInPhotos = false`) e estes slots são SUGESTÃO, para as fotos saírem no mesmo padrão
 * em toda entrada.
 */
export const CHECKIN_PHOTO_SLOTS: PhotoSlot[] = ["FrontLeft", "FrontRight", "RearRight", "RearLeft", "Dashboard"];

export const UPLOAD_STATUS_LABELS: Record<UploadStatus, string> = {
    Pending: "Enviando",
    Uploaded: "Enviada",
    Failed: "Falhou",
};

export const ACCEPTANCE_KIND_LABELS: Record<AcceptanceKind, string> = {
    CheckIn: "Entrada do veículo",
    QuoteApproval: "Aprovação do orçamento",
    Delivery: "Entrega do veículo",
};

export const ACCEPTANCE_METHOD_LABELS: Record<AcceptanceMethod, string> = {
    ScreenSignature: "Assinou na tela",
    PublicLink: "Assinou pelo link no celular",
    ManualEvidence: "Evidência registrada pela equipe",
    ThirdParty: "Retirado por terceiro",
    Refused: "Recusou assinar (com testemunha)",
};

export const CONTACT_CHANNEL_LABELS: Record<ContactChannel, string> = {
    Phone: "Ligação",
    WhatsApp: "WhatsApp",
    InPerson: "Pessoalmente",
};

export const CONTACT_RESULT_LABELS: Record<ContactResult, string> = {
    NoAnswer: "Não atendeu",
    WillThink: "Vai pensar",
    WantsSchedule: "Quer agendar",
    NotInterested: "Não quer",
    Other: "Outro",
};

export const FISCAL_DOCUMENT_TYPE_LABELS: Record<FiscalDocumentType, string> = {
    None: "Sem nota",
    NFSe: "NFS-e",
    NFe: "NF-e",
    Cupom: "Cupom",
};

export const PAYMENT_STATUS_LABELS: Record<PaymentStatus, string> = {
    Pending: "A receber",
    Partial: "Parcial",
    Paid: "Pago",
    Later: "Pagar depois",
    NotApplicable: "Não se aplica",
};

// ── Zonas de avaria (18 zonas de DOMINIO §2.6) ────────────────────────────

export interface DamageZone {
    /** Código gravado em `VehicleDamage.Zone`. */
    code: string;
    label: string;
    /** Caixa aproximada sobre a silhueta (0–100 em % do SVG) para o `DamageMap`. */
    x: number;
    y: number;
    w: number;
    h: number;
}

/** Os 18 códigos são fechados pelo domínio; as caixas servem só para desenhar os alvos de toque. */
export const DAMAGE_ZONES: DamageZone[] = [
    { code: "front_bumper", label: "Para-choque dianteiro", x: 34, y: 2, w: 32, h: 9 },
    { code: "hood", label: "Capô", x: 32, y: 12, w: 36, h: 13 },
    { code: "windshield", label: "Para-brisa", x: 33, y: 26, w: 34, h: 9 },
    { code: "roof", label: "Teto", x: 34, y: 36, w: 32, h: 20 },
    { code: "door_fl", label: "Porta dianteira esq.", x: 19, y: 36, w: 14, h: 10 },
    { code: "door_fr", label: "Porta dianteira dir.", x: 67, y: 36, w: 14, h: 10 },
    { code: "door_rl", label: "Porta traseira esq.", x: 19, y: 47, w: 14, h: 10 },
    { code: "door_rr", label: "Porta traseira dir.", x: 67, y: 47, w: 14, h: 10 },
    { code: "fender_fl", label: "Para-lama diant. esq.", x: 19, y: 14, w: 14, h: 11 },
    { code: "fender_fr", label: "Para-lama diant. dir.", x: 67, y: 14, w: 14, h: 11 },
    { code: "quarter_rl", label: "Lateral tras. esq.", x: 19, y: 58, w: 14, h: 11 },
    { code: "quarter_rr", label: "Lateral tras. dir.", x: 67, y: 58, w: 14, h: 11 },
    { code: "trunk", label: "Tampa do porta-malas", x: 32, y: 70, w: 36, h: 13 },
    { code: "rear_bumper", label: "Para-choque traseiro", x: 34, y: 84, w: 32, h: 9 },
    { code: "glass_left", label: "Vidros esquerdos", x: 10, y: 36, w: 8, h: 22 },
    { code: "glass_right", label: "Vidros direitos", x: 82, y: 36, w: 8, h: 22 },
    { code: "mirrors", label: "Espelhos", x: 10, y: 26, w: 8, h: 8 },
    { code: "wheels", label: "Rodas e pneus", x: 82, y: 70, w: 8, h: 14 },
];

export const DAMAGE_ZONE_LABELS: Record<string, string> = Object.fromEntries(DAMAGE_ZONES.map((z) => [z.code, z.label]));

export const damageZoneLabel = (code: string) => DAMAGE_ZONE_LABELS[code] ?? code;

// ── Combustível (0–8 gravado, 5 chips na tela — PLANO §6.5) ───────────────

export interface FuelChip {
    /** Valor gravado em `FuelLevelIn` (oitavos do medidor). */
    value: number;
    label: string;
}

export const FUEL_LEVEL_CHIPS: FuelChip[] = [
    { value: 0, label: "Reserva" },
    { value: 2, label: "1/4" },
    { value: 4, label: "1/2" },
    { value: 6, label: "3/4" },
    { value: 8, label: "Cheio" },
];

/** Rótulo de qualquer valor 0–8 (inclusive os do ajuste fino, que não têm chip). */
export function fuelLevelLabel(level: number | null | undefined): string {
    if (level === null || level === undefined) return "—";
    // Clampa antes de procurar o chip: valor fora da faixa (dado velho, erro de digitação) ainda lê bem.
    const clamped = Math.min(8, Math.max(0, Math.round(level)));
    const chip = FUEL_LEVEL_CHIPS.find((c) => c.value === clamped);
    return chip ? chip.label : `${clamped}/8`;
}

// ── Motivos de cancelamento (DOMINIO §3 · T06, T08, T12, T18) ─────────────

export interface MotivoOpcao {
    id: string;
    label: string;
}

/** Motivos aceitos por status de origem; o backend valida (motivo obrigatório no cancelamento). */
export const CANCEL_REASONS_BY_STATUS: Partial<Record<ServiceOrderStatus, MotivoOpcao[]>> = {
    Contact: [
        { id: "sem_retorno", label: "Cliente não retornou" },
        { id: "nao_quer", label: "Cliente não quer" },
        { id: "outro", label: "Outro" },
    ],
    Scheduled: [
        { id: "no_show", label: "Não compareceu" },
        { id: "cliente_desistiu", label: "Cliente desistiu" },
        { id: "outro", label: "Outro" },
    ],
    QuoteSent: [
        { id: "recusa_total", label: "Recusou o orçamento" },
        { id: "desistencia", label: "Desistiu do serviço" },
        { id: "outro", label: "Outro" },
    ],
};

export const CANCEL_REASONS_DEFAULT: MotivoOpcao[] = [
    { id: "cliente_desistiu", label: "Cliente desistiu" },
    { id: "duplicada", label: "OS duplicada" },
    { id: "outro", label: "Outro" },
];

export const cancelReasons = (status: ServiceOrderStatus): MotivoOpcao[] => CANCEL_REASONS_BY_STATUS[status] ?? CANCEL_REASONS_DEFAULT;

export const CANCEL_REASON_LABELS: Record<string, string> = Object.fromEntries(
    [...Object.values(CANCEL_REASONS_BY_STATUS).flat(), ...CANCEL_REASONS_DEFAULT].filter(Boolean).map((m) => [m!.id, m!.label]),
);

export const cancelReasonLabel = (id: string | null | undefined) => (id ? (CANCEL_REASON_LABELS[id] ?? id) : "—");

// ── Ações contextuais (TELAS §3.6: uma primária por status) ───────────────

export interface AcaoDaOs {
    /** Chave estável usada também em `acoesPermitidas` do detalhe. */
    key: string;
    label: string;
    /** Status alvo quando a ação é uma transição direta. */
    para?: ServiceOrderStatus;
    permission?: string;
    /** `true` quando a ação precisa de um formulário antes de chamar a API. */
    pedeDados?: boolean;
}

/**
 * Ação primária sugerida por status. O servidor é a autoridade: a tela cruza isto com
 * `transicoesPermitidas`/`acoesPermitidas` do detalhe antes de mostrar o botão.
 */
export const ACAO_PRIMARIA: Partial<Record<ServiceOrderStatus, AcaoDaOs>> = {
    Contact: { key: "dar_entrada", label: "Dar entrada", permission: "os.criar" },
    Scheduled: { key: "chegou", label: "Chegou", para: "CheckedIn", permission: "os.criar" },
    CheckedIn: { key: "orcar", label: "Orçar", permission: "orcamento.editar" },
    Diagnosing: { key: "orcar", label: "Orçar", permission: "orcamento.editar" },
    QuoteSent: { key: "reenviar_orcamento", label: "Reenviar orçamento", permission: "orcamento.enviar" },
    Approved: { key: "iniciar", label: "Iniciar", para: "InProgress", permission: "execucao.apontar" },
    InProgress: { key: "marcar_pronto", label: "Marcar pronto", para: "Ready", permission: "execucao.marcar_pronto", pedeDados: true },
    WaitingParts: { key: "peca_chegou", label: "Peça chegou", para: "InProgress", permission: "execucao.pedir_peca" },
    Ready: { key: "entregar", label: "Entregar", permission: "os.entregar" },
    Delivered: { key: "imprimir", label: "Imprimir" },
    Cancelled: { key: "desfazer_cancelamento", label: "Desfazer cancelamento", permission: "os.desfazer_cancelamento", pedeDados: true },
};

// ── Formatadores ──────────────────────────────────────────────────────────

export const KM_FORMAT = new Intl.NumberFormat("pt-BR");

/** `146900` → `"146.900 km"`. */
export const kmLabel = (km: number | null | undefined) => (km === null || km === undefined ? "—" : `${KM_FORMAT.format(km)} km`);

const MONEY_FORMAT = new Intl.NumberFormat("pt-BR", { style: "currency", currency: "BRL" });

export const moneyLabel = (valor: number | null | undefined) => (valor === null || valor === undefined ? "—" : MONEY_FORMAT.format(valor));

/** Data e hora curtas: `"06/12 14:03"`. Vazio → "—". */
export function dataHora(iso: string | null | undefined): string {
    if (!iso) return "—";
    const d = new Date(iso);
    if (Number.isNaN(d.getTime())) return "—";
    return d.toLocaleString("pt-BR", { day: "2-digit", month: "2-digit", hour: "2-digit", minute: "2-digit" });
}

export function dataCurta(iso: string | null | undefined): string {
    if (!iso) return "—";
    const d = new Date(iso);
    if (Number.isNaN(d.getTime())) return "—";
    return d.toLocaleDateString("pt-BR", { day: "2-digit", month: "2-digit", year: "numeric" });
}

export function hora(iso: string | null | undefined): string {
    if (!iso) return "—";
    const d = new Date(iso);
    if (Number.isNaN(d.getTime())) return "—";
    return d.toLocaleTimeString("pt-BR", { hour: "2-digit", minute: "2-digit" });
}

/**
 * Prazo em linguagem de oficina: "em 3 h", "há 2 h" (atrasado), "amanhã 18:00".
 * Mecânico com a mão suja lê isto de longe, então é curto de propósito.
 */
export function prazoRelativo(iso: string | null | undefined, agora = new Date()): string {
    if (!iso) return "sem prazo";
    const d = new Date(iso);
    if (Number.isNaN(d.getTime())) return "sem prazo";
    const minutos = Math.round((d.getTime() - agora.getTime()) / 60000);
    const absoluto = Math.abs(minutos);
    if (absoluto < 60) return minutos >= 0 ? `em ${absoluto} min` : `há ${absoluto} min`;
    const horas = Math.round(absoluto / 60);
    if (horas < 24) return minutos >= 0 ? `em ${horas} h` : `há ${horas} h`;
    const dias = Math.round(horas / 24);
    return minutos >= 0 ? `em ${dias} ${dias === 1 ? "dia" : "dias"}` : `há ${dias} ${dias === 1 ? "dia" : "dias"}`;
}

/** Rótulo do status (reexportado para quem só importa `labels/os`). */
export const osStatusLabel = (status: ServiceOrderStatus) => SERVICE_ORDER_STATUS_LABELS[status] ?? status;

export const osStatusPublicoLabel = (status: ServiceOrderStatus) => STATUS_PUBLICO_LABELS[status] ?? SERVICE_ORDER_STATUS_LABELS[status] ?? status;
