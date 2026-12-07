// Radar (API.md §14): a fila de sugestões e as decisões que se tomam sobre cada uma.
// Toda chamada HTTP do módulo mora aqui; páginas e componentes só usam `radarApi`.
// O integrador registra em `lib/api/index.ts` como `radar`.
//
// Contrato VINCULANTE: nomes de rota e de campo vêm de API.md §14 — o backend é escrito contra o
// mesmo documento. ACRÉSCIMOS deste módulo, todos documentados no relatório do agente:
//   · `rodapeOptOut` na prévia (TELAS §5.4 pede o rodapé FIXO não editável abaixo do campo: a tela
//     precisa mostrar o texto exato que o cliente vai ler, e o link depende do token do cliente);
//   · `prioridadeRotulo`, `sinalRotulo` e `origemRotulo` prontos nos cartões (o chip e o sheet de
//     evidência mostram texto, e o front não deveria manter um segundo mapa de 23 sinais);
//   · `exibicoes` no cartão e `limiteDeCaracteres` na prévia (o contador do textarea sai do servidor);
//   · `porSinal` nas métricas (RAD-07 pede o funil; por sinal é o que diz qual REGRA vende).
import { request } from "./client";
import type {
    NotApplicableReason,
    OutboxStatus,
    PlanStatus,
    PlateFormat,
    RadarPriority,
    RadarSuggestionStatus,
    SeloDeNivel,
    ServiceOrderOrigin,
    ServiceOrderStatus,
    UserRole,
    VehicleCategory,
} from "./types";

// ── Tipos de resposta ──────────────────────────────────────────────────────

/** Mesma forma de `VeiculoResumo` (API §0): `imagemUrl` e `logoUrl` são rotas do próprio backend. */
export interface VeiculoDoRadar {
    id: string;
    placa: string | null;
    placaFormatada: string;
    formatoPlaca: PlateFormat;
    marca: string;
    modelo: string;
    familia: string;
    anoModelo: number | null;
    cor: string | null;
    kmAtual: number;
    imagemUrl: string | null;
    logoUrl: string | null;
    categoria: VehicleCategory;
}

export interface ClienteDoRadar {
    id: string;
    primeiroNome: string;
    nome: string;
    temWhatsApp: boolean;
    consentimentoMarketing: boolean;
    /** ISO `yyyy-MM-dd`. */
    ultimaVisitaEm: string | null;
    totalOs: number;
    /**
     * Nível do cliente, embutido (API §25). No cartão do Radar é onde ele mais vale: a decisão é
     * ligar ou não para este cliente. A fila inteira vem de uma consulta só.
     */
    selo?: SeloDeNivel | null;
}

/** Um sinal detectado pelas regras, com a origem que o chip de evidência abre (DOMINIO §5.2). */
export interface SinalDoRadar {
    code: string;
    priority: RadarPriority;
    priorityRotulo: string;
    /** Rótulo curto (≤ 40 caracteres): "Último óleo há 11 meses". */
    label: string;
    detail: string | null;
    /** `MaintenancePlan`, `ChecklistResult`, `QuoteItem`, `ServiceWarranty`… */
    sourceEntityType: string | null;
    sourceEntityId: string | null;
    /** ISO `yyyy-MM-dd`. */
    sourceDate: string | null;
    /** Como a origem se chama na tela ("OS #1180", "Troca de óleo e filtro"). */
    sourceLabel: string | null;
    origemRotulo: string;
    maintenanceTypeId: string | null;
    /** Nome da REGRA em pt-BR ("Óleo vencido") — diferente de `label`, que é o fato daquele carro. */
    sinalRotulo: string;
}

export interface ServicoDoRadar {
    id: string;
    nome: string;
    preco: number;
}

/** Por que o Match não manda mensagem — quem decide é o servidor (`RadarMapas.MotivoNaoEnviavel`). */
export type MotivoNaoEnviavel = "sem_contato" | "sem_whatsapp" | "sem_autorizacao";

/** Cartão do deck (item de `GET /api/radar/fila`). */
export interface CartaoDoRadar {
    id: string;
    prioridade: RadarPriority;
    prioridadeRotulo: string;
    score: number;
    veiculo: VeiculoDoRadar | null;
    cliente: ClienteDoRadar | null;
    headline: string;
    body: string;
    messagePreview: string;
    sinais: SinalDoRadar[];
    servicosSugeridos: ServicoDoRadar[];
    kmEstimado: number | null;
    kmEhEstimado: boolean;
    /** Falso = cliente sem WhatsApp/consentimento: o Match vira "Registrar contato". */
    enviavel: boolean;
    /**
     * QUAL dado falta (decidido no servidor, API §14): `"sem_contato"`, `"sem_whatsapp"` ou
     * `"sem_autorizacao"`; `null` quando não falta nada. A tela não infere — ela mostrava
     * "Não quer mensagens" para cliente sem telefone nenhum, porque `temWhatsApp` nasce `true`.
     */
    motivoNaoEnviavel: MotivoNaoEnviavel | null;
    /** Texto veio do fallback determinístico — mostra o chip "Sugestão automática". */
    iaFallback: boolean;
    expiraEm: string;
    puladaPorMim: boolean;
    exibicoes: number;
}

export interface FilaDoRadar {
    items: CartaoDoRadar[];
    proximoCursor: string | null;
    totalHoje: number;
    vistosHoje: number;
    matchesHoje: number;
    puladasHoje: number;
    whatsappConectado: boolean;
    iaDisponivel: boolean;
}

export interface OsDoHistorico {
    id: string;
    numero: number;
    status: ServiceOrderStatus;
    statusRotulo: string;
    entregueEm: string | null;
    km: number | null;
    total: number;
    resumo: string | null;
}

export interface PlanoDoHistorico {
    id: string;
    tipo: string;
    status: PlanStatus;
    statusRotulo: string;
    ultimaEm: string | null;
    ultimoKm: number | null;
    proximaEm: string | null;
    proximoKm: number | null;
}

export interface MensagemDoHistorico {
    id: string;
    evento: string;
    corpo: string;
    status: OutboxStatus;
    enviadaEm: string | null;
}

export interface SugestaoAnterior {
    id: string;
    prioridade: RadarPriority;
    status: RadarSuggestionStatus;
    statusRotulo: string;
    headline: string;
    geradaEm: string;
    decididaEm: string | null;
    motivo: NotApplicableReason | null;
}

export interface DetalheDoRadar {
    cartao: CartaoDoRadar;
    ultimasOs: OsDoHistorico[];
    plano: PlanoDoHistorico[];
    mensagens: MensagemDoHistorico[];
    sugestoesAnteriores: SugestaoAnterior[];
}

export interface DestinatarioDaPrevia {
    id: string;
    nome: string;
    primeiroNome: string;
    /** null para quem não tem `clientes.telefone_completo`. */
    telefone: string | null;
    telefoneMascarado: string;
    temWhatsApp: boolean;
    consentimentoMarketing: boolean;
}

export interface ResponsavelDaPrevia {
    id: string;
    nome: string;
    papel: UserRole;
    papelRotulo: string;
}

export interface ModeloDaPrevia {
    id: string;
    nome: string;
    corpo: string;
}

export interface PreviaDoRadar {
    mensagem: string;
    /** Rodapé FIXO que o sistema anexa no envio (não editável na tela). */
    rodapeOptOut: string;
    destinatario: DestinatarioDaPrevia | null;
    /** Quando a mensagem sai, se agora estiver fora da janela de envio; null = sai já. */
    agendadaPara: string | null;
    itensSugeridos: ServicoDoRadar[];
    filas: string[];
    filaPadrao: UserRole;
    responsaveis: ResponsavelDaPrevia[];
    modelos: ModeloDaPrevia[];
    /** `os_aberta`, `ja_decidida`… */
    bloqueios: string[];
    enviavel: boolean;
    limiteDeCaracteres: number;
    osAbertaId: string | null;
    osAbertaNumero: number | null;
}

export interface RegenerarResponse {
    ok: boolean;
    messagePreview: string;
    aviso: string | null;
}

export interface AgendamentoDoMatch {
    /** `yyyy-MM-dd`. */
    data: string;
    /** `HH:mm`. */
    hora: string;
    minutos?: number | null;
    baiaId?: string | null;
    mecanicoId?: string | null;
}

export interface MatchRequest {
    mensagem?: string | null;
    servicoIds?: string[] | null;
    filaPapel?: UserRole | null;
    responsavelId?: string | null;
    enviarMensagem: boolean;
    agendamento?: AgendamentoDoMatch | null;
}

export interface OsDoMatch {
    id: string;
    numero: number;
    status: ServiceOrderStatus;
    statusRotulo: string;
    origem: ServiceOrderOrigin;
    filaPapel: UserRole | null;
    responsavelId: string | null;
    veiculo: VeiculoDoRadar | null;
    cliente: ClienteDoRadar | null;
    atualizadoEm: string;
}

export interface MatchResponse {
    os: OsDoMatch;
    outbox: { id: string; status: OutboxStatus; agendadaPara: string } | null;
    sugestao: { id: string; status: RadarSuggestionStatus };
    notificados: string[];
    agendamentoId: string | null;
    /** `sem_consentimento`… — avisos que não bloqueiam. */
    avisos: string[];
}

export interface DecisaoResponse {
    id: string;
    status: RadarSuggestionStatus;
    statusRotulo: string;
    /** Até quando o botão "Desfazer" do toast vale (ISO). */
    desfazerAte: string | null;
    sinaisParaRevisar: string[] | null;
}

export interface GerarResponse {
    geradas: number;
    criticas: number;
    limiteRestanteHoje: number;
}

export interface FunilPorUsuario {
    usuarioId: string | null;
    usuario: string;
    matches: number;
    respondidas: number;
    entregues: number;
    receita: number;
}

export interface FunilPorSinal {
    sinal: string;
    sinalRotulo: string;
    geradas: number;
    matches: number;
    entregues: number;
    receita: number;
}

export interface MetricasDoRadar {
    de: string;
    ate: string;
    geradas: number;
    exibidas: number;
    puladas: number;
    adiadas: number;
    naoSeAplica: number;
    expiradas: number;
    matches: number;
    respondidas: number;
    agendadas: number;
    entregues: number;
    receita: number;
    taxaDeMatch: number;
    taxaDeResposta: number;
    taxaDeConversao: number;
    porUsuario: FunilPorUsuario[];
    porSinal: FunilPorSinal[];
}

export interface AlertaDeRegra {
    sinal: string;
    sinalRotulo: string;
    vezes: number;
    ultimaEm: string | null;
    motivos: string[];
    motivosRotulos: string[];
    tipoManutencaoId: string | null;
}

/** Filtro do painel esquerdo do desktop (API §14). */
export interface RadarFiltro {
    prioridade?: RadarPriority | null;
    sinal?: string | null;
    incluirPuladas?: boolean;
    cursor?: string | null;
    limite?: number;
}

export interface NaoSeAplicaRequest {
    motivo: NotApplicableReason;
    detalhe?: string | null;
    registros?: { tipoId: string; data?: string | null; km?: number | null }[] | null;
}

// ── Chamadas ───────────────────────────────────────────────────────────────

const base = "/radar";

export const radarApi = {
    /** A fila na ordem deste usuário; dispara refil no servidor quando cai abaixo de 10. */
    fila: (filtro: RadarFiltro = {}) =>
        request<FilaDoRadar>(`${base}/fila`, {
            query: {
                cursor: filtro.cursor ?? undefined,
                limite: filtro.limite ?? undefined,
                incluirPuladas: filtro.incluirPuladas ? "true" : undefined,
                prioridade: filtro.prioridade ?? undefined,
                sinal: filtro.sinal ?? undefined,
            },
        }),

    /** Cartão + painel lateral (histórico do veículo). */
    detalhe: (id: string) => request<DetalheDoRadar>(`${base}/sugestoes/${id}`),

    /**
     * Contador de exibição. O deck junta os eventos e manda de vez em quando: um POST por cartão
     * rolado gastaria dados do mecânico no 4G do pátio por nada.
     */
    exibida: (id: string, vezes = 1) => request<void>(`${base}/sugestoes/${id}/exibida`, { method: "POST", body: { vezes } }),

    previa: (id: string) => request<PreviaDoRadar>(`${base}/sugestoes/${id}/previa`),

    /** IA-R2: devolve `ok:false` com o texto ANTERIOR quando a IA falha — nunca perde a edição. */
    regenerar: (id: string, tom: string, mensagemAtual: string) =>
        request<RegenerarResponse>(`${base}/sugestoes/${id}/regenerar`, {
            method: "POST",
            body: { tom, mensagemAtual },
        }),

    match: (id: string, corpo: MatchRequest) => request<MatchResponse>(`${base}/sugestoes/${id}/match`, { method: "POST", body: corpo }),

    pular: (id: string) => request<DecisaoResponse>(`${base}/sugestoes/${id}/pular`, { method: "POST" }),

    adiar: (id: string, dias: number) => request<DecisaoResponse>(`${base}/sugestoes/${id}/adiar`, { method: "POST", body: { dias } }),

    naoSeAplica: (id: string, corpo: NaoSeAplicaRequest) => request<DecisaoResponse>(`${base}/sugestoes/${id}/nao-se-aplica`, { method: "POST", body: corpo }),

    desfazer: (id: string) => request<DecisaoResponse>(`${base}/sugestoes/${id}/desfazer`, { method: "POST" }),

    /** "Gerar mais agora" (Dono/Gerente), até 3×/dia → `429 limite_geracao_diaria`. */
    gerar: () => request<GerarResponse>(`${base}/gerar`, { method: "POST" }),

    metricas: (de?: string, ate?: string) => request<MetricasDoRadar>(`${base}/metricas`, { query: { de, ate } }),

    alertasDeRegra: () => request<AlertaDeRegra[]>(`${base}/regras/alertas`),
};

/** Chaves do TanStack Query: `["radar", tenantId, ...]` (CONTEXTO §5.2). */
export const radarKeys = {
    todas: (tenantId: string | null | undefined) => ["radar", tenantId ?? null] as const,
    fila: (tenantId: string | null | undefined, filtro: RadarFiltro) => ["radar", tenantId ?? null, "fila", filtro] as const,
    detalhe: (tenantId: string | null | undefined, id: string) => ["radar", tenantId ?? null, "sugestao", id] as const,
    previa: (tenantId: string | null | undefined, id: string) => ["radar", tenantId ?? null, "previa", id] as const,
    metricas: (tenantId: string | null | undefined, de?: string, ate?: string) => ["radar", tenantId ?? null, "metricas", de ?? null, ate ?? null] as const,
    alertas: (tenantId: string | null | undefined) => ["radar", tenantId ?? null, "regras"] as const,
};
