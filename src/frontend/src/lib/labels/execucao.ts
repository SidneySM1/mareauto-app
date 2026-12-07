// Rótulos pt-BR do módulo `execucao` (CONTEXTO §6; DOMINIO §7). Espelha `Rotulos.Execucao.cs`.
// O integrador re-exporta daqui em `src/lib/labels.ts` — por isso NADA aqui importa de `@/lib/labels`
// (barril): o ciclo deixaria a função indefinida em tempo de avaliação.
//
// Vocabulário de oficina, não de software: o mecânico lê "Trocar", não "Replace"; "Pedida", não
// "Requested". A tela é usada com a mão suja, no celular — texto curto e direto.
import type {
    ChecklistKind,
    ChecklistState,
    ExecutionStatus,
    PartRequestStatus,
    PartRequestUrgency,
    PauseReason,
    WorkLogSource,
    WorkLogType,
} from "@/lib/api/types";

export const WORK_LOG_TYPE_LABELS: Record<WorkLogType, string> = {
    Diagnosis: "Diagnóstico",
    Work: "Serviço",
    Rework: "Retrabalho",
};

export const WORK_LOG_SOURCE_LABELS: Record<WorkLogSource, string> = {
    Timer: "Cronômetro",
    Manual: "Lançado à mão",
};

export const PAUSE_REASON_LABELS: Record<PauseReason, string> = {
    WaitingPart: "Esperando peça",
    WaitingApproval: "Esperando aprovação",
    Break: "Pausa",
    OtherJob: "Outro serviço",
    Other: "Outro motivo",
};

/** Ordem dos chips da folha de pausa: os dois primeiros são os motivos reais do dia a dia. */
export const PAUSE_REASON_ORDER: PauseReason[] = ["WaitingPart", "WaitingApproval", "Break", "OtherJob", "Other"];

/** Uma linha explicando o que cada motivo provoca — o mecânico decide sabendo a consequência. */
export const PAUSE_REASON_HINTS: Record<PauseReason, string> = {
    WaitingPart: "Vamos sugerir registrar o pedido de peça e parar a OS.",
    WaitingApproval: "O serviço fica parado até o cliente responder.",
    Break: "Almoço, café, fim do turno.",
    OtherJob: "Você vai atender outro carro agora.",
    Other: "Conte o motivo na observação.",
};

export const PART_REQUEST_URGENCY_LABELS: Record<PartRequestUrgency, string> = {
    Normal: "Normal",
    Blocking: "Para o serviço",
};

export const PART_REQUEST_URGENCY_HINTS: Record<PartRequestUrgency, string> = {
    Normal: "Dá para seguir trabalhando enquanto a peça não chega.",
    Blocking: "O carro para: a OS vai para Aguardando peças e o cronômetro é pausado.",
};

export const PART_REQUEST_STATUS_LABELS: Record<PartRequestStatus, string> = {
    Requested: "Pedida",
    Picked: "Separada",
    Delivered: "Entregue",
    Cancelled: "Cancelada",
};

export const PART_REQUEST_STATUS_COLORS: Record<PartRequestStatus, "gray" | "warning" | "success" | "error" | "brand"> = {
    Requested: "warning",
    Picked: "brand",
    Delivered: "success",
    Cancelled: "gray",
};

export const CHECKLIST_KIND_LABELS: Record<ChecklistKind, string> = {
    CheckIn: "Entrada",
    Inspection: "Inspeção",
};

export const CHECKLIST_STATE_LABELS: Record<ChecklistState, string> = {
    Ok: "OK",
    Attention: "Atenção",
    Replace: "Trocar",
    Missing: "Ausente",
    NotChecked: "Não verificado",
};

/** Cor semântica por estado (o TriStateControl pinta o botão selecionado). */
export const CHECKLIST_STATE_COLORS: Record<ChecklistState, "gray" | "success" | "warning" | "error"> = {
    Ok: "success",
    Attention: "warning",
    Replace: "error",
    Missing: "error",
    NotChecked: "gray",
};

/** Ordem dos botões do controle: OK · Atenção · Trocar · Ausente. */
export const CHECKLIST_STATE_ORDER: ChecklistState[] = ["Ok", "Attention", "Replace", "Missing"];

export const EXECUTION_STATUS_LABELS: Record<ExecutionStatus, string> = {
    NotStarted: "A fazer",
    InProgress: "Fazendo",
    Blocked: "Travado",
    Done: "Feito",
    Skipped: "Não feito",
};

export const EXECUTION_STATUS_COLORS: Record<ExecutionStatus, "gray" | "brand" | "warning" | "success" | "error"> = {
    NotStarted: "gray",
    InProgress: "brand",
    Blocked: "warning",
    Done: "success",
    Skipped: "error",
};

export const BLOCK_REASON_LABELS: Record<string, string> = {
    Part: "Esperando peça",
    ThirdParty: "Com terceiro",
    Approval: "Esperando aprovação",
};

export const TIRE_POSITION_LABELS: Record<string, string> = {
    FL: "Dianteiro esquerdo",
    FR: "Dianteiro direito",
    RL: "Traseiro esquerdo",
    RR: "Traseiro direito",
    SPARE: "Estepe",
};

/** Rótulo do botão primário do card do pátio. */
export const PATIO_ACTION_LABELS: Record<string, string> = {
    iniciar: "Iniciar",
    pausar: "Pausar",
    retomar: "Retomar",
    marcar_pronto: "Marcar pronto",
    ver: "Ver OS",
};

export const PATIO_FILTER_LABELS: Record<string, string> = {
    hoje: "Hoje",
    todas: "Todas",
    aguardando_pecas: "Aguardando peças",
};

/** Estado vazio por filtro (TELAS §3.3). */
export const PATIO_EMPTY_LABELS: Record<string, { title: string; description: string }> = {
    hoje: { title: "Nenhuma OS para hoje", description: "Bom descanso! Quando chegar carro, ele aparece aqui." },
    todas: { title: "Nenhum carro no pátio", description: "As OS aparecem aqui quando o veículo é recebido." },
    aguardando_pecas: { title: "Nada aguardando peças", description: "Nenhum serviço está parado esperando peça." },
};

/**
 * Duração em texto curto: `0 min`, `45 min`, `1h20`, `12h`. Usada no cronômetro, nos totais e nos
 * cards — por isso é curta: o card do pátio tem pouco espaço e é lido de longe.
 */
export function duracaoLabel(minutos: number | null | undefined): string {
    const total = Math.max(0, Math.round(minutos ?? 0));
    if (total < 60) return `${total} min`;
    const horas = Math.floor(total / 60);
    const resto = total % 60;
    return resto === 0 ? `${horas}h` : `${horas}h${String(resto).padStart(2, "0")}`;
}

/** Cronômetro em `mm:ss`/`h:mm:ss` — só no Stopwatch, que atualiza a cada segundo. */
export function cronometroLabel(segundos: number): string {
    const total = Math.max(0, Math.floor(segundos));
    const h = Math.floor(total / 3600);
    const m = Math.floor((total % 3600) / 60);
    const s = total % 60;
    const mm = String(m).padStart(2, "0");
    const ss = String(s).padStart(2, "0");
    return h > 0 ? `${h}:${mm}:${ss}` : `${mm}:${ss}`;
}

/**
 * Segundos decorridos desde `inicioEm` (ISO do SERVIDOR) até `agora`. Nunca negativo: o relógio do
 * celular do mecânico pode estar adiantado, e um cronômetro contando para trás seria pior do que um
 * parado em zero.
 */
export function segundosDecorridos(inicioEm: string | null | undefined, agora: number = Date.now()): number {
    if (!inicioEm) return 0;
    const inicio = Date.parse(inicioEm);
    if (Number.isNaN(inicio)) return 0;
    return Math.max(0, Math.floor((agora - inicio) / 1000));
}

/** Progresso dos itens em texto: `3/5`. */
export function progressoLabel(concluidos: number, total: number): string {
    return `${Math.min(concluidos, total)}/${total}`;
}
