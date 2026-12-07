// Rótulos pt-BR da tela de Configurações (TELAS §3.29; DOMINIO §2.2), espelhando
// `MareAuto.API.Common.Rotulos.Configuracoes`.
//
// TODO nome aqui leva o prefixo `CFG_`. Com `export *` no barril `lib/labels.ts`, um nome repetido
// em dois módulos não dá erro de compilação — só deixa o nome INDEFINIDO em quem importa do barril
// (a lição da Onda 2b, registrada lá). Este módulo foi escrito em paralelo com radar, estoque,
// relatórios e busca, então o prefixo é a garantia de não colidir.
//
// O que NÃO está aqui, de propósito, porque já existe: `BAY_TYPE_LABELS`/`bayTypeLabel` e
// `WEEKDAY_LABELS`/`weekdayLabel` (labels/agenda), `CHECKLIST_KIND_LABELS` e `TIRE_POSITION_LABELS`
// (labels/execucao), `MODULE_LABELS`/`moduleLabel` (labels/base) e
// `MAINTENANCE_CRITICALITY_LABELS` (labels/manutencao). Importe de lá.
import type { BayType, ModulosFlags } from "@/lib/api/types";

/** As oito abas da tela, na ordem; o `id` vive na URL (`/configuracoes?aba=modulos`). */
export const CFG_ABAS = [
    { id: "oficina", label: "Oficina" },
    { id: "modulos", label: "Módulos" },
    { id: "parametros", label: "Atendimento" },
    { id: "termos", label: "Termos" },
    { id: "chips", label: "Chips de queixa" },
    { id: "agenda", label: "Baias e horários" },
    { id: "checklists", label: "Checklists" },
    { id: "manutencao", label: "Manutenção" },
] as const;

export type AbaDeConfiguracoes = (typeof CFG_ABAS)[number]["id"];

/** Chaves dos módulos opcionais (REQUISITOS §1), na ordem em que a aba Módulos os mostra. */
export const CFG_MODULOS: (keyof ModulosFlags)[] = ["estoque", "financeiro", "comissao", "pesquisa", "radar", "filiais"];

/**
 * Uma linha dizendo O QUE PASSA A EXISTIR quando o módulo liga. É o texto ao lado de cada toggle:
 * o dono da oficina não sabe o que é "StockEnabled", e um toggle sem explicação é um toggle que
 * ninguém mexe — ou que alguém mexe sem entender.
 */
export const CFG_MODULO_DESCRICOES: Record<keyof ModulosFlags, string> = {
    estoque: "Liga saldo, mínimo e compras das peças; o pedido de peça passa a reservar e baixar do estoque.",
    financeiro: "Liga recebimentos, contas a receber e PIX na entrega; o total da OS deixa de ser só informativo.",
    comissao: "Calcula a comissão de cada serviço executado e abre a tela de comissões.",
    pesquisa: "Manda a pesquisa de satisfação depois da entrega e abre a tela com as notas.",
    radar: "Liga a fila de sugestões de contato (Radar) na barra inferior e no menu.",
    filiais: "Permite mais de uma filial, com baias, agenda e OS por filial.",
    niveis: "Classifica cliente e equipe pelo que o sistema já mede, com benefícios por nível. A marca Cliente+ é separada da escada e pode ser dada na mão.",
    niveisCliente: "Dentro de Níveis: liga a escada do cliente e a marca Cliente+.",
    niveisEquipe: "Dentro de Níveis: liga os níveis da equipe, com comissão e autonomia por nível.",
};

/** O que o dono perde de imediato ao desligar — nenhum dado é apagado, só some da tela. */
export const CFG_MODULO_AO_DESLIGAR: Record<keyof ModulosFlags, string> = {
    estoque: "A peça volta a ser só linha de preço no orçamento e o pedido de peça vira texto livre para a recepção.",
    financeiro: 'A entrega passa a mostrar só "Pagamento recebido" com observação.',
    comissao: "As comissões param de ser geradas; as que existem ficam guardadas.",
    pesquisa: "A pesquisa deixa de ser enviada e a tela Satisfação some do menu.",
    radar: "O Radar sai da barra inferior e do menu; o lote diário não roda.",
    filiais: "O sistema volta a trabalhar com uma filial só.",
    niveis: "Os selos somem do cliente e da equipe, e nenhum desconto, prioridade ou comissão por nível é aplicado. As classificações ficam guardadas.",
    niveisCliente: "Os selos do cliente e a marca Cliente+ somem; os níveis da equipe continuam.",
    niveisEquipe: "Os níveis da equipe somem; a escada do cliente continua.",
};

/** Observação fixa da aba: é a pergunta que todo dono faz antes de desligar algo. */
export const CFG_AVISO_MODULOS = "Desligar um módulo não apaga nada: as telas somem e os dados ficam guardados, prontos para quando você religar.";

/** Só o Dono liga e desliga módulos (REQUISITOS §3, `configuracoes.modulos`). */
export const CFG_AVISO_SO_DONO = "Só o dono da oficina pode ligar e desligar módulos.";

/** Grupos da aba Atendimento, na ordem em que aparecem. */
export const CFG_GRUPOS_DE_PARAMETRO = [
    { id: "orcamento", label: "Orçamento e garantia", descricao: "Validade, lembrete ao cliente e garantia padrão dos serviços." },
    { id: "checkin", label: "Check-in e pronto", descricao: "O que o sistema exige antes de enviar orçamento e antes de marcar pronto." },
    { id: "comercial", label: "Valores e desconto", descricao: "Valor da hora, desconto sem aprovação e sinal para peças." },
    { id: "manutencao", label: "Manutenção preventiva", descricao: 'Quando um item passa a contar como "vence em breve".' },
    { id: "mensagens", label: "Janelas de mensagem", descricao: "Horários em que o sistema pode falar com cliente e equipe." },
    { id: "radar", label: "Radar", descricao: "Quantos contatos por dia, carências e cancelamento automático." },
    { id: "operacao", label: "Operação e avisos", descricao: "OS parada, tolerância de prazo, resumos e pós-entrega." },
] as const;

export type GrupoDeParametro = (typeof CFG_GRUPOS_DE_PARAMETRO)[number]["id"];

/** Nome em português de cada parâmetro (DOMINIO §2.2). */
export const CFG_PARAMETRO_LABELS: Record<string, string> = {
    quoteValidityDays: "Validade do orçamento (dias)",
    quoteReminderHours: "Lembrar o cliente depois de (horas)",
    defaultWarrantyDays: "Garantia padrão (dias)",
    defaultWarrantyKm: "Garantia padrão (km)",
    requireCheckInPhotos: "Exigir fotos no check-in",
    minCheckInPhotos: "Mínimo de fotos",
    requireFullCheckIn: "Exigir check-in completo",
    requireChecklistOnReady: "Exigir checklist para marcar pronto",
    requireAfterPhotoOnReady: "Exigir foto do depois",
    readyNotCollectedWhatsAppHours: "Avisar pronto não retirado depois de (horas)",
    defaultDailyKm: "Km por dia estimado",
    maintenanceDueSoonDays: "Vence em breve (dias)",
    maintenanceDueSoonKm: "Vence em breve (km)",
    maintenanceReminderDaysBefore: "Antecedência do lembrete (dias)",
    sendWindowStart: "Cliente: a partir de",
    sendWindowEnd: "Cliente: até",
    reactiveWindowEnd: "Resposta a cliente: até",
    teamWindowStart: "Equipe: a partir de",
    teamWindowEnd: "Equipe: até",
    marketingMaxPerCustomerPerWeek: "Máximo de mensagens por cliente na semana",
    mechanicCanSendQuote: "Mecânico pode enviar orçamento",
    mechanicCanDeliver: "Mecânico pode entregar o veículo",
    mechanicSeesCustomerPhone: "Mecânico vê o telefone do cliente",
    radarDailyLimit: "Sugestões por dia",
    radarBatchHour: "Hora de montar a fila",
    radarSuggestionTtlDays: "Validade da sugestão (dias)",
    radarVehicleCooldownDays: "Carência do veículo (dias)",
    radarCustomerCooldownDays: "Carência do cliente (dias)",
    radarReentryAfterExpireDays: "Volta à fila depois de (dias)",
    radarDefaultQueueRole: "Fila vai para",
    radarContactNoReplyHours: "Avisar contato sem retorno depois de (horas)",
    radarContactAutoCancelDays: "Cancelar contato sem retorno depois de (dias)",
    googleReviewUrl: "Link de avaliação no Google",
    defaultHourlyRate: "Valor da hora de mão de obra",
    maxDiscountPercentWithoutApproval: "Desconto máximo sem aprovação (%)",
    depositPercentForParts: "Sinal para peças (%)",
    staleOsHours: "Avisar OS parada depois de (horas)",
    dailySummaryEnabled: "Resumo diário para o dono",
    dailySummaryHour: "Hora do resumo diário",
    weeklySummaryEnabled: "Resumo semanal",
    promisedAtOverdueGraceMinutes: "Tolerância do prazo (minutos)",
    surveyDelayHours: "Pesquisa depois da entrega (horas)",
    followUpDelayDays: '"Tudo certo?" depois da entrega (dias)',
};

/** Dica curta sob o campo, quando o nome não basta. */
export const CFG_PARAMETRO_DICAS: Record<string, string> = {
    quoteReminderHours: "0 desliga o lembrete.",
    radarContactAutoCancelDays: "0 desliga o cancelamento automático.",
    depositPercentForParts: "0 não exige sinal.",
    marketingMaxPerCustomerPerWeek: "Vale para Radar, preventiva e aniversário juntos.",
    reactiveWindowEnd: "Vale só quando o cliente escreveu primeiro.",
    defaultDailyKm: "Usado quando o veículo ainda não tem média própria.",
    googleReviewUrl: "Aparece para quem der nota 9 ou 10 na pesquisa.",
    requireFullCheckIn: "Checklist de entrada, avarias e assinatura antes de enviar orçamento.",
    maxDiscountPercentWithoutApproval: "Acima disso, só dono ou gerente aprova.",
    radarDailyLimit: "Entre 10 e 100.",
};

/** Faixas aceitas (espelham `SettingsFaixas` no backend) — a tela avisa antes de o servidor recusar. */
export const CFG_FAIXAS: Record<string, { min: number; max: number }> = {
    quoteValidityDays: { min: 1, max: 90 },
    quoteReminderHours: { min: 0, max: 168 },
    defaultWarrantyDays: { min: 0, max: 1095 },
    defaultWarrantyKm: { min: 0, max: 200000 },
    minCheckInPhotos: { min: 1, max: 12 },
    readyNotCollectedWhatsAppHours: { min: 1, max: 336 },
    defaultDailyKm: { min: 1, max: 1000 },
    maintenanceDueSoonDays: { min: 1, max: 180 },
    maintenanceDueSoonKm: { min: 100, max: 20000 },
    maintenanceReminderDaysBefore: { min: 0, max: 90 },
    marketingMaxPerCustomerPerWeek: { min: 0, max: 10 },
    radarDailyLimit: { min: 10, max: 100 },
    radarSuggestionTtlDays: { min: 1, max: 60 },
    radarVehicleCooldownDays: { min: 0, max: 365 },
    radarCustomerCooldownDays: { min: 0, max: 365 },
    radarReentryAfterExpireDays: { min: 0, max: 365 },
    radarContactNoReplyHours: { min: 1, max: 720 },
    radarContactAutoCancelDays: { min: 0, max: 365 },
    staleOsHours: { min: 1, max: 720 },
    dailySummaryHour: { min: 0, max: 23 },
    promisedAtOverdueGraceMinutes: { min: 0, max: 480 },
    surveyDelayHours: { min: 1, max: 168 },
    followUpDelayDays: { min: 1, max: 60 },
    defaultHourlyRate: { min: 0, max: 100000 },
    maxDiscountPercentWithoutApproval: { min: 0, max: 100 },
    depositPercentForParts: { min: 0, max: 100 },
};

/** Papéis que podem receber a fila do Radar (DOMINIO §2.2). */
export const CFG_PAPEIS_DA_FILA = [
    { id: "Receptionist", label: "Recepção" },
    { id: "Sales", label: "Comercial" },
] as const;

/**
 * Fusos brasileiros, para o Select da aba Oficina (IANA — FUN-07).
 * O tipo é declarado: sem ele a união inferida (itens com e sem `supportingText`) não tem a
 * propriedade, e `f.supportingText` não compila.
 */
export const CFG_FUSOS: { id: string; label: string; supportingText?: string }[] = [
    { id: "America/Sao_Paulo", label: "Brasília (GMT-3)", supportingText: "SP, RJ, MG, PR, SC, RS, GO, DF, ES, BA, SE, AL, PE, PB, RN, CE, PI, MA, TO" },
    { id: "America/Manaus", label: "Manaus (GMT-4)", supportingText: "AM, MT, MS, RO, RR" },
    { id: "America/Rio_Branco", label: "Rio Branco (GMT-5)", supportingText: "AC e oeste do AM" },
    { id: "America/Belem", label: "Belém (GMT-3)", supportingText: "PA, AP" },
    { id: "America/Noronha", label: "Fernando de Noronha (GMT-2)" },
];

/** Tipos de baia no Select (rótulo vem de `BAY_TYPE_LABELS`, em labels/agenda). */
export const CFG_TIPOS_DE_BAIA: BayType[] = ["Lift", "Pit", "Alignment", "Floor", "Outdoor", "Bodyshop"];

/** Limites de texto (API §3). */
export const CFG_MAX_TERMO = 8000;
export const CFG_MAX_CHIPS = 20;
export const CFG_MAX_TAMANHO_CHIP = 40;

/** Aviso fixo da aba Termos: o termo assinado fica congelado na OS. */
export const CFG_AVISO_TERMOS = "As OS já assinadas guardam o termo que estava valendo na hora; o texto novo vale para as próximas.";

/** Explicação de uma aba que depende de módulo que não está no ar. */
export const CFG_ABA_INDISPONIVEL: Record<string, string> = {
    checklists: "Os modelos de checklist vivem no módulo Pátio, que não está no ar nesta instalação.",
    manutencao: "Os intervalos de manutenção vivem no módulo Manutenção preventiva, que não está no ar nesta instalação.",
    agenda: "As baias e os horários vivem no módulo Agenda, que não está no ar nesta instalação.",
};

export const cfgAbaLabel = (aba: string) => CFG_ABAS.find((a) => a.id === aba)?.label ?? aba;

export const cfgParametroLabel = (chave: string) => CFG_PARAMETRO_LABELS[chave] ?? chave;

export const cfgModuloDescricao = (modulo: keyof ModulosFlags) => CFG_MODULO_DESCRICOES[modulo] ?? "";

/** Texto do contador de um campo com limite ("1.234 de 8.000"). */
export const cfgContador = (atual: number, maximo: number) => `${atual.toLocaleString("pt-BR")} de ${maximo.toLocaleString("pt-BR")}`;
