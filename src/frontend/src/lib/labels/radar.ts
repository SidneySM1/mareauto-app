// Rótulos pt-BR do módulo radar, espelhando `MareAuto.API.Common.Rotulos.Radar`.
// O integrador re-exporta em `src/lib/labels.ts` (que é só barril).
//
// `RADAR_PRIORITY_LABELS` e `radarPriorityLabel` NÃO estão aqui: já existem em `labels/base.ts`
// (a fundação precisa deles para o card do Início). Com `export *` no barril, repetir o nome não
// daria erro de compilação — deixaria o nome INDEFINIDO em quem importa. Então aqui só entra o que
// é exclusivo do deck, e a tela importa a prioridade de `@/lib/labels/base`.
import type { NotApplicableReason, RadarPriority, RadarSuggestionStatus } from "@/lib/api/types";

export const RADAR_STATUS_LABELS: Record<RadarSuggestionStatus, string> = {
    Queued: "Na fila",
    Matched: "Match",
    Snoozed: "Adiada",
    NotApplicable: "Não se aplica",
    Expired: "Expirada",
};

/** Cor do chip de prioridade (TELAS §5.2: Crítica vermelho / Alta laranja / Média amarelo / Baixa cinza). */
export const RADAR_PRIORITY_COLORS: Record<RadarPriority, "error" | "orange" | "warning" | "gray"> = {
    Critical: "error",
    High: "orange",
    Medium: "warning",
    Low: "gray",
};

/**
 * Classes do chip de prioridade SOBRE A FOTO do modelo. Não dá para usar o `Badge` aqui: ele é
 * pensado para fundo de superfície, e sobre foto o contraste some. Estes tons são tokens de
 * utilidade (nunca cor literal) com fundo sólido, que é o que mantém a leitura no sol do pátio.
 */
export const RADAR_PRIORITY_CHIP: Record<RadarPriority, string> = {
    Critical: "bg-error-solid text-white",
    High: "bg-utility-orange-600 text-white",
    Medium: "bg-warning-solid text-white",
    Low: "bg-tertiary text-secondary",
};

/** Cor da borda do chip de evidência, pela faixa do sinal. */
export const RADAR_EVIDENCE_COLORS: Record<RadarPriority, string> = {
    Critical: "ring-error_subtle text-error-primary",
    High: "ring-warning_subtle text-warning-primary",
    Medium: "ring-secondary text-secondary",
    Low: "ring-secondary text-tertiary",
};

export const NOT_APPLICABLE_REASON_LABELS: Record<NotApplicableReason, string> = {
    DoneElsewhere: "Já fez em outro lugar",
    VehicleSold: "Vendeu o carro",
    WrongData: "O dado está errado",
    CustomerDeclined: "Cliente pediu para não receber",
    Other: "Outro motivo",
};

/** O que cada motivo faz no sistema — a tela diz isso ANTES de a pessoa confirmar (DOMINIO §5.5). */
export const NOT_APPLICABLE_REASON_EFFECTS: Record<NotApplicableReason, string> = {
    DoneElsewhere: "Registramos o serviço como feito fora e recalculamos o plano preventivo.",
    VehicleSold: "O veículo sai do Radar e dos lembretes.",
    WrongData: "Abrimos a ficha do veículo para você corrigir; estes sinais ficam de fora por 180 dias.",
    CustomerDeclined: "Desligamos as mensagens de marketing deste cliente (reversível na ficha).",
    Other: "Só registramos o motivo.",
};

/** Ordem dos motivos no sheet: do mais comum para o menos (TELAS §5.5). */
export const NOT_APPLICABLE_REASONS: NotApplicableReason[] = ["DoneElsewhere", "VehicleSold", "WrongData", "CustomerDeclined", "Other"];

/** Opções de adiamento (RAD-05); 30 é o padrão. */
export const RADAR_SNOOZE_DAYS = [7, 30, 90] as const;
export const RADAR_SNOOZE_DEFAULT = 30;

export const radarSnoozeLabel = (dias: number) => (dias === 7 ? "1 semana" : dias === 30 ? "1 mês" : "3 meses");

/** Tons do "Regenerar" (IA-R2, IA.md §3). */
export const RADAR_TONES = [
    { id: "curto", label: "Mais curto" },
    { id: "caloroso", label: "Mais caloroso" },
    { id: "direto", label: "Mais direto" },
] as const;

export type RadarTone = (typeof RADAR_TONES)[number]["id"];

/**
 * Nome de cada sinal de DOMINIO §5.2, em pt-BR. A API já devolve `sinalRotulo` pronto em cada
 * cartão; este mapa existe para o FILTRO por tipo de sinal, que precisa dos nomes antes de existir
 * qualquer cartão na tela.
 */
export const RADAR_SIGNAL_LABELS: Record<string, string> = {
    brake_pads_overdue: "Pastilhas de freio vencidas",
    timing_belt_overdue: "Correia dentada vencida ou sem registro",
    brake_fluid_overdue: "Fluido de freio vencido",
    tires_worn: "Pneu gasto",
    safety_item_rejected: "Item de segurança recusado",
    safety_checklist_replace: "Checklist de segurança pedindo troca",
    oil_overdue: "Óleo vencido",
    filters_overdue: "Filtros vencidos",
    spark_plugs_overdue: "Velas vencidas",
    battery_aging: "Bateria antiga",
    general_inspection_overdue: "Revisão geral vencida",
    recommended_item_rejected: "Serviço recomendado recusado",
    customer_reactivation: "Cliente para reativar",
    plan_due_soon: "Preventiva perto do prazo",
    alignment_overdue: "Alinhamento vencido",
    coolant_overdue: "Arrefecimento vencido",
    transmission_fluid_overdue: "Óleo de câmbio vencido",
    no_record_high_km: "Sem registro com km alto",
    warranty_expiring: "Garantia vencendo",
    seasonal: "Sazonal",
    relationship_touch: "Contato de relacionamento",
    mileage_stale: "Km sem atualização",
    review_request: "Pedido de avaliação",
};

/** Os 23 códigos na ordem de DOMINIO §5.2 (Crítica → Baixa), para o filtro do painel. */
export const RADAR_SIGNAL_CODES = Object.keys(RADAR_SIGNAL_LABELS);

export const radarSignalLabel = (codigo: string) => RADAR_SIGNAL_LABELS[codigo] ?? codigo;

export const radarStatusLabel = (status: RadarSuggestionStatus) => RADAR_STATUS_LABELS[status] ?? status;

export const notApplicableReasonLabel = (motivo: NotApplicableReason) => NOT_APPLICABLE_REASON_LABELS[motivo] ?? motivo;

/** Origem do sinal como o sheet de evidência mostra. */
export const RADAR_SOURCE_LABELS: Record<string, string> = {
    MaintenancePlan: "Plano preventivo",
    ChecklistResult: "Checklist",
    QuoteItem: "Orçamento",
    ServiceWarranty: "Garantia",
    ServiceOrder: "Ordem de serviço",
    SatisfactionSurvey: "Pesquisa de satisfação",
    Vehicle: "Veículo",
    Customer: "Cliente",
};

export const radarSourceLabel = (entidade: string | null | undefined) => (entidade && RADAR_SOURCE_LABELS[entidade]) || "Histórico";

/** Textos de estado do deck (TELAS §5.6) num lugar só, porque a tela e o modo lista usam os mesmos. */
export const RADAR_TEXTS = {
    tituloDaPagina: "Radar",
    subtitulo: "Sugestões de contato com base no histórico da oficina",
    vazioTitulo: "Você viu tudo por hoje",
    vazioDescricao: "A próxima fila sai às 03:00. Dá para gerar mais agora se precisar.",
    primeiraVezTitulo: "O Radar aprende com o histórico da oficina",
    primeiraVezDescricao: "Assim que houver veículos com histórico de manutenção, as sugestões aparecem aqui.",
    erroTitulo: "Não deu para carregar o Radar",
    semWhatsapp: "WhatsApp desconectado: o Match continua e a mensagem fica na fila de envio.",
    semIa: "IA indisponível: os textos saem no modo automático.",
    chipAutomatico: "Sugestão automática",
    // TRÊS tarjas, e não duas, porque mandam a recepção para lugares diferentes: "sem contato" é
    // cadastro vazio, "sem WhatsApp" é telefone que não é WhatsApp (as duas se arrumam no cadastro),
    // e "não quer mensagens" é vontade do cliente, que ninguém arruma.
    //
    // Qual aparece é decisão do SERVIDOR (`motivoNaoEnviavel`), não desta tela. Antes a tela
    // adivinhava por `temWhatsApp`, que nasce `true` no cadastro: cliente sem telefone nenhum
    // aparecia como "Não quer mensagens" — acusando de uma recusa que nunca houve, e mandando a
    // recepção procurar um "não" que não existia.
    semContato: "Sem contato",
    semWhatsappNoCliente: "Sem WhatsApp",
    semAutorizacao: "Não quer mensagens",
    offline: "Sem conexão. As ações entram na fila e saem quando a internet voltar.",
} as const;

/** Legenda de atalhos do desktop (TELAS §5.3). */
export const RADAR_SHORTCUTS: { keys: string; label: string }[] = [
    { keys: "↓ / J", label: "Próxima sugestão" },
    { keys: "↑ / K", label: "Anterior" },
    { keys: "Enter / M", label: "Match" },
    { keys: "S", label: "Pular" },
    { keys: "A", label: "Adiar" },
    { keys: "X", label: "Não se aplica" },
    { keys: "E", label: "Focar a mensagem" },
    { keys: "Esc", label: "Fechar / sair" },
];
