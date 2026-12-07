// Execução / Pátio (API.md §9) e a reatribuição em lote (§2). Toda chamada HTTP do módulo mora aqui;
// páginas e componentes só usam `execucaoApi`. O integrador registra em `lib/api/index.ts` como
// `execucao`.
//
// Contrato VINCULANTE: nomes de rota, campo e formato vêm de API.md §9 — o backend é escrito contra o
// mesmo documento. Os objetos resumidos (`OsResumo`, `VeiculoResumo`) são os de API §0, já tipados em
// `lib/api/types.ts` pela fundação.
import { request } from "./client";
import type { PageParams, Paged } from "./client";
import type {
    AttachmentStage,
    ChecklistKind,
    ChecklistState,
    ExecutionStatus,
    OsResumo,
    PartRequestStatus,
    PartRequestUrgency,
    PauseReason,
    PhotoSlot,
    VeiculoResumo,
    WorkLogSource,
    WorkLogType,
} from "./types";

// ── Pátio (§3.3) ───────────────────────────────────────────────────────────

/** Filtro segmentado da tela: Hoje | Todas | Aguardando peças. */
export type PatioFiltro = "hoje" | "todas" | "aguardando_pecas";

/** Ação primária do card — um botão grande, sempre a próxima ação certa. */
export type AcaoPatio = "iniciar" | "pausar" | "retomar" | "marcar_pronto" | "ver";

export interface Cronometro {
    ativo: boolean;
    /** ISO UTC; o relógio é do SERVIDOR (RN-21) — o front só conta a partir daqui. */
    inicioEm: string | null;
    minutosAcumulados: number;
}

export interface ItensResumo {
    total: number;
    concluidos: number;
    bloqueados: number;
}

export interface PedidosPecaResumo {
    abertos: number;
    bloqueantes: number;
}

export interface PatioCard {
    os: OsResumo;
    acaoPrimaria: AcaoPatio;
    acaoPrimariaRotulo: string;
    cronometro: Cronometro;
    itensResumo: ItensResumo;
    pedidosPeca: PedidosPecaResumo;
    queixa: string | null;
    kmAtual: number | null;
}

export interface CargaDoMecanico {
    mecanicoId: string;
    nome: string;
    cor: string | null;
    abertas: number;
    emExecucao: number;
}

export interface PatioResposta {
    itens: PatioCard[];
    /** Só vem para quem tem `execucao.patio_geral`. */
    cargas: CargaDoMecanico[];
    filtro: PatioFiltro;
    patioGeral: boolean;
}

// ── Visão do mecânico (§9) ─────────────────────────────────────────────────

export interface ItemDeExecucao {
    id: string;
    round: number;
    /** `Labor` | `Part` | `Fee` | `Discount` | `ThirdParty`. */
    tipo: string;
    /** `Manual` | `Kit` | `Radar` | `Ai` | `Checklist` | `Warranty`. */
    origem: string;
    descricao: string;
    explicacao: string | null;
    /** `Safety` | `Recommended` | `Optional`. */
    urgencia: string;
    /** `Pending` | `Approved` | `Rejected` | `Deferred`. */
    aprovacao: string;
    execucao: ExecutionStatus;
    execucaoRotulo: string;
    /** `Part` | `ThirdParty` | `Approval`. */
    motivoBloqueio: string | null;
    motivoBloqueioRotulo: string | null;
    motivoSkip: string | null;
    executorId: string | null;
    minutosEstimados: number | null;
    minutosApontados: number;
    quantidade: number;
}

export interface Apontamento {
    id: string;
    quoteItemId: string | null;
    usuarioId: string;
    usuarioNome: string | null;
    tipo: WorkLogType;
    tipoRotulo: string;
    origem: WorkLogSource;
    origemRotulo: string;
    inicioEm: string;
    fimEm: string | null;
    minutos: number;
    ativo: boolean;
    motivoPausa: PauseReason | null;
    motivoPausaRotulo: string | null;
    nota: string | null;
}

export interface TotalPorItem {
    quoteItemId: string | null;
    descricao: string | null;
    minutos: number;
}

export interface TotalPorUsuario {
    usuarioId: string;
    nome: string | null;
    minutos: number;
}

export interface ApontamentosResposta {
    itens: Apontamento[];
    minutosTotais: number;
    porItem: TotalPorItem[];
    porUsuario: TotalPorUsuario[];
}

export interface PedidoDePeca {
    id: string;
    osId: string;
    osNumero: number | null;
    quoteItemId: string | null;
    pecaId: string | null;
    descricao: string;
    quantidade: number;
    urgencia: PartRequestUrgency;
    urgenciaRotulo: string;
    status: PartRequestStatus;
    statusRotulo: string;
    /** `YYYY-MM-DD`. */
    previsao: string | null;
    nota: string | null;
    solicitanteId: string;
    solicitanteNome: string | null;
    atendidoPorId: string | null;
    atendidoPorNome: string | null;
    atendidoEm: string | null;
    criadoEm: string;
    /** Só na fila do estoquista (a OS do pedido). */
    veiculo: VeiculoResumo | null;
    clienteNome: string | null;
}

export interface ItemDeChecklist {
    id: string;
    rotulo: string;
    grupo: string | null;
    ordem: number;
    maintenanceTypeId: string | null;
    servicoSugeridoId: string | null;
    /** `FL` | `FR` | `RL` | `RR` | `SPARE`. */
    posicaoPneu: string | null;
    posicaoPneuRotulo: string | null;
    resultadoId: string | null;
    estado: ChecklistState;
    estadoRotulo: string;
    nota: string | null;
    twiOk: boolean | null;
    pressaoPsi: number | null;
    verificadoEm: string | null;
    verificadoPorId: string | null;
    /** Item de orçamento criado a partir do achado (RN-25). */
    quoteItemId: string | null;
    podeAdicionarAoOrcamento: boolean;
}

export interface ChecklistDaOs {
    templateId: string;
    nome: string;
    tipo: ChecklistKind;
    tipoRotulo: string;
    padrao: boolean;
    exigidoNoPronto: boolean;
    respondidos: number;
    total: number;
    /** `8/20`. */
    progresso: string;
    itens: ItemDeChecklist[];
}

export interface FotoDaEtapa {
    id: string;
    etapa: AttachmentStage | null;
    slot: PhotoSlot | null;
    url: string | null;
    legenda: string | null;
    visivelCliente: boolean;
    em: string | null;
}

export interface PreProntoResumo {
    podeMarcar: boolean;
    motivos: string[];
    itensAprovados: number;
    itensEmAberto: string[];
    pedidosPecaAbertos: number;
    checklistPendente: string[];
    cronometrosAbertos: number;
    exigeFotoDepois: boolean;
    temFotoDepois: boolean;
    /**
     * NIVEIS §3.3 — o nível desta pessoa dispensa a conferência de outra: ela pode fechar uma OS que
     * não é dela. `false` com o módulo desligado.
     */
    autonomiaDoNivel: boolean;
    /** Nível que concedeu a autonomia; `null` quando não há. */
    nivelNome: string | null;
}

export interface ExecucaoDaOs {
    os: OsResumo;
    queixa: string | null;
    diagnostico: string | null;
    cronometro: Cronometro;
    itens: ItemDeExecucao[];
    apontamentos: Apontamento[];
    minutosTotais: number;
    pedidosPeca: PedidoDePeca[];
    checklists: ChecklistDaOs[];
    fotos: FotoDaEtapa[];
    pronto: PreProntoResumo;
    acoesPermitidas: string[];
    rowVersion: number | null;
}

// ── Respostas de ação ──────────────────────────────────────────────────────

export interface FechouAnterior {
    workLogId: string;
    osNumero: number | null;
    osId: string;
    motivo: string;
    minutos: number;
}

export interface CronometroResposta {
    workLogId: string;
    inicioEm: string | null;
    minutos: number;
    /** O apontamento que foi encerrado para este começar (RN-21). */
    fechouAnterior: FechouAnterior | null;
    /** Código da transição aplicada (T10/T19/T27). */
    transicao: string | null;
    /** `aguardando_pecas` quando a pausa foi por peça: a tela oferece "Pedir peça". */
    sugestao: string | null;
    os: OsResumo | null;
}

export interface PedidoDePecaResposta {
    pedido: PedidoDePeca;
    transicao: string | null;
    apontamentoPausado: boolean;
    os: OsResumo | null;
}

export interface RespostaDeChecklist {
    item: ItemDeChecklist;
    podeAdicionarAoOrcamento: boolean;
    progresso: string;
}

export interface MarcarProntoResposta {
    os: OsResumo;
    itensConcluidos: number;
    cronometrosFechados: number;
}

export interface ReatribuirOsResultado {
    reatribuidas: number;
}

// ── Corpos de requisição ───────────────────────────────────────────────────

export interface IniciarCronometroBody {
    tipo?: WorkLogType;
    quoteItemId?: string | null;
}

export interface PausarCronometroBody {
    motivo: PauseReason;
    nota?: string | null;
}

export interface ApontamentoManualBody {
    tipo: WorkLogType;
    quoteItemId?: string | null;
    /** ISO UTC. */
    inicio: string;
    fim: string;
    nota: string;
    /** Só gerente/dono lança para outra pessoa. */
    usuarioId?: string | null;
}

export interface ExecucaoDeItemBody {
    status: ExecutionStatus;
    motivoSkip?: string | null;
    /** Obrigatório quando `status = Blocked`. */
    bloqueio?: "Part" | "ThirdParty" | "Approval" | null;
    executorId?: string | null;
}

export interface NovoPedidoDePecaBody {
    pecaId?: string | null;
    descricao?: string | null;
    quantidade?: number;
    urgencia?: PartRequestUrgency;
    quoteItemId?: string | null;
    /** `YYYY-MM-DD`. */
    previsao?: string | null;
    nota?: string | null;
}

export interface AtualizarPedidoDePecaBody {
    status: PartRequestStatus;
    nota?: string | null;
    previsao?: string | null;
}

export interface RespostaDeChecklistBody {
    estado: ChecklistState;
    nota?: string | null;
    twiOk?: boolean | null;
    pressaoPsi?: number | null;
}

export interface FilaDePedidosParams extends PageParams {
    status?: PartRequestStatus;
    osId?: string;
}

const os = (osId: string) => `/execucao/os/${encodeURIComponent(osId)}`;

export const execucaoApi = {
    /** Cards do pátio (EXE-01). `mecanicoId` só tem efeito para quem tem `execucao.patio_geral`. */
    patio: (filtro: PatioFiltro = "hoje", mecanicoId?: string | null) => request<PatioResposta>("/execucao/patio", { query: { filtro, mecanicoId } }),

    /** Visão do mecânico de uma OS: itens, apontamentos, checklists, peças, fotos e pré-conferência. */
    daOs: (osId: string) => request<ExecucaoDaOs>(os(osId)),

    apontamentos: (osId: string) => request<ApontamentosResposta>(`${os(osId)}/apontamentos`),

    /** Inicia o cronômetro; fecha o aberto anterior do usuário (RN-21) e pode disparar T10/T19. */
    iniciar: (osId: string, body: IniciarCronometroBody = {}) => request<CronometroResposta>(`${os(osId)}/cronometro/iniciar`, { method: "POST", body }),

    pausar: (osId: string, body: PausarCronometroBody) => request<CronometroResposta>(`${os(osId)}/cronometro/pausar`, { method: "POST", body }),

    retomar: (osId: string, body: IniciarCronometroBody = {}) => request<CronometroResposta>(`${os(osId)}/cronometro/retomar`, { method: "POST", body }),

    /** Lançamento manual (`execucao.apontar_manual`): exige nota e não dispara transição. */
    apontamentoManual: (osId: string, body: ApontamentoManualBody) => request<Apontamento>(`${os(osId)}/apontamento-manual`, { method: "POST", body }),

    /** Status de execução do item (EXE-03). `Skipped` exige `motivoSkip` (RN-24). */
    itemExecucao: (osId: string, itemId: string, body: ExecucaoDeItemBody) =>
        request<ItemDeExecucao>(`${os(osId)}/itens/${encodeURIComponent(itemId)}/execucao`, { method: "PATCH", body }),

    pedidosDaOs: (osId: string) => request<PedidoDePeca[]>(`${os(osId)}/pedidos-peca`),

    /** `urgencia: "Blocking"` leva a OS para Aguardando peças (T20/T22) e pausa o cronômetro. */
    pedirPeca: (osId: string, body: NovoPedidoDePecaBody) => request<PedidoDePecaResposta>(`${os(osId)}/pedidos-peca`, { method: "POST", body }),

    /** Fila do estoquista/recepção (`execucao.separar_peca`). Sem `status`, só os em aberto. */
    fila: (params: FilaDePedidosParams = {}) =>
        request<Paged<PedidoDePeca>>("/execucao/pedidos-peca", {
            query: { status: params.status, osId: params.osId, page: params.page, pageSize: params.pageSize },
        }),

    /** Último `Delivered` bloqueante dispara T25 e desbloqueia os itens. */
    atualizarPedido: (id: string, body: AtualizarPedidoDePecaBody) =>
        request<PedidoDePecaResposta>(`/execucao/pedidos-peca/${encodeURIComponent(id)}`, { method: "PATCH", body }),

    checklists: (osId: string) => request<ChecklistDaOs[]>(`${os(osId)}/checklists`),

    /** Salvamento por item (EXE-05): a rede do pátio cai, o que já foi marcado não se perde. */
    responderChecklist: (osId: string, templateId: string, itemId: string, body: RespostaDeChecklistBody) =>
        request<RespostaDeChecklist>(`${os(osId)}/checklists/${encodeURIComponent(templateId)}/itens/${encodeURIComponent(itemId)}`, { method: "PUT", body }),

    /** RN-25 — achado vira item do orçamento (`Source=Checklist`). Exige `orcamento.editar`. */
    adicionarAoOrcamento: (osId: string, resultadoId: string, body: { servicoDoCatalogoId?: string | null; quantidade?: number } = {}) =>
        request<RespostaDeChecklist>(`${os(osId)}/checklists/resultados/${encodeURIComponent(resultadoId)}/adicionar-ao-orcamento`, { method: "POST", body }),

    /** T23. 409 `transicao_invalida` traz `motivos[]` em `ApiError.data`. */
    marcarPronto: (osId: string, body: { marcarTodosComoExecutados?: boolean; rowVersion?: number } = {}) =>
        request<MarcarProntoResposta>(`${os(osId)}/marcar-pronto`, { method: "POST", body }),

    /**
     * Reatribuição em lote (EQP-04, API §2). A rota vive no grupo da Equipe mas é deste módulo
     * (mexe em `ServiceOrder` e usa `execucao.reatribuir_lote`); `equipeApi.reatribuirOs` chama a
     * mesma rota — as duas existem porque cada tela importa a própria `lib/api`.
     */
    reatribuirOs: (deUsuarioId: string, body: { paraUsuarioId: string; data?: string }) =>
        request<ReatribuirOsResultado>(`/equipe/${encodeURIComponent(deUsuarioId)}/reatribuir-os`, { method: "POST", body }),
};

/** Chaves do TanStack Query do módulo (CONTEXTO §5.2): sempre ["execucao", tenantId, ...]. */
export const execucaoKeys = {
    todas: (tenantId: string | null | undefined) => ["execucao", tenantId ?? null] as const,
    patio: (tenantId: string | null | undefined, filtro: PatioFiltro, mecanicoId?: string | null) =>
        ["execucao", tenantId ?? null, "patio", filtro, mecanicoId ?? null] as const,
    os: (tenantId: string | null | undefined, osId: string) => ["execucao", tenantId ?? null, "os", osId] as const,
    apontamentos: (tenantId: string | null | undefined, osId: string) => ["execucao", tenantId ?? null, "apontamentos", osId] as const,
    checklists: (tenantId: string | null | undefined, osId: string) => ["execucao", tenantId ?? null, "checklists", osId] as const,
    pedidosDaOs: (tenantId: string | null | undefined, osId: string) => ["execucao", tenantId ?? null, "pedidos-os", osId] as const,
    fila: (tenantId: string | null | undefined, params: FilaDePedidosParams) => ["execucao", tenantId ?? null, "fila", params] as const,
};
