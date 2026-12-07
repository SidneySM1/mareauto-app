// Ordem de serviço (API.md §7) e acompanhamento público (§7.1). Toda chamada HTTP do módulo mora aqui;
// páginas e componentes só usam `osApi`. O integrador registra em `lib/api/index.ts` como `os`.
//
// Contrato VINCULANTE: nomes de rota, de campo e formatos vêm de API.md §7 — o backend é escrito contra
// o mesmo documento, então nada aqui é inventado. Onde o documento descreve o conteúdo em prosa (o
// detalhe da OS, por exemplo) os campos seguem exatamente as palavras usadas lá, em camelCase.
import { request, requestBlob } from "./client";
import type { PageParams, Paged } from "./client";
import type {
    AcceptanceKind,
    AcceptanceMethod,
    ApprovalStatus,
    AttachmentKind,
    AttachmentStage,
    ChecklistState,
    ClienteResumo,
    ContactChannel,
    ContactResult,
    DamageSeverity,
    DamageType,
    DecisionChannel,
    ExecutionStatus,
    FiscalDocumentType,
    NoteVisibility,
    OsResumo,
    PaymentStatus,
    PhotoSlot,
    QuoteStatus,
    ServiceOrderOrigin,
    ServiceOrderPriority,
    ServiceOrderStatus,
    UploadStatus,
    Urgency,
    UsuarioResumo,
    VeiculoResumo,
    WarrantyStatus,
} from "./types";

// ── Lista e kanban ─────────────────────────────────────────────────────────

export interface OsFiltro extends PageParams {
    /** Repete a chave na query (`status=CheckedIn&status=Ready`). */
    status?: ServiceOrderStatus[];
    mecanicoId?: string;
    baiaId?: string;
    origem?: ServiceOrderOrigin;
    /** `YYYY-MM-DD`. */
    de?: string;
    ate?: string;
    clienteAguardando?: boolean;
    /** `true` troca a lista para Entregue/Cancelado (aba Fechadas). */
    fechadas?: boolean;
}

export interface KanbanColuna {
    status: ServiceOrderStatus;
    total: number;
    /** Até 50 por coluna (API §7). */
    itens: OsResumo[];
}

export interface KanbanResposta {
    colunas: KanbanColuna[];
}

// ── Detalhe ────────────────────────────────────────────────────────────────

export interface OsFiscal {
    tipo: FiscalDocumentType;
    numero: string | null;
    emitidaEm: string | null;
    url: string | null;
}

/** OS completa (DOMINIO §2.6) — o resumo de API §0 mais o que só o detalhe traz. */
export interface OsCompleta extends OsResumo {
    prioridade: ServiceOrderPriority;
    queixa: string;
    diagnostico: string | null;
    dtc: string[] | null;
    notasInternas: string | null;
    kmEntrada: number | null;
    kmSaida: number | null;
    combustivelEntrada: number | null;
    itensDeixados: string | null;
    checkInIncompleto: boolean;
    baiaId: string | null;
    baiaNome: string | null;
    agendamentoId: string | null;
    radarSugestaoId: string | null;
    filaPapel: string | null;
    responsavel: UsuarioResumo | null;
    garantiaDeOsId: string | null;
    garantiaDeOsNumero: number | null;
    recebidaEm: string | null;
    prontaEm: string | null;
    entregueEm: string | null;
    canceladaEm: string | null;
    motivoCancelamento: string | null;
    clienteRespondeuEm: string | null;
    totalMaoDeObra: number;
    totalPecas: number;
    totalTaxas: number;
    totalTerceiros: number;
    totalDesconto: number;
    totalPago: number;
    statusPagamento: PaymentStatus;
    /** Snapshot de `DeliveryTermText` gravado na entrega (vai para a impressão). */
    termoEntrega: string | null;
    fiscal: OsFiscal | null;
    criadaEm: string;
    /** `xmin` (API §0): devolvido no GET e exigido nas ações de edição. */
    rowVersion: number;
}

export interface AvariaOs {
    id: string;
    /** Código de uma das 18 zonas (DOMINIO §2.6 · `DAMAGE_ZONES` em labels/os.ts). */
    zona: string;
    tipo: DamageType;
    severidade: DamageSeverity;
    descricao: string | null;
    preExistente: boolean;
    anexoId: string | null;
    anexoUrl: string | null;
}

export interface CheckInOs {
    km: number | null;
    /** 0–8 (oitavos do medidor); a interface mostra 5 chips. */
    combustivel: number | null;
    itensDeixados: string | null;
    observacoes: string | null;
    clientePresente: boolean;
    concluidoEm: string | null;
    realizadoPor: UsuarioResumo | null;
    realizadoEm: string | null;
    avarias: AvariaOs[];
    checklist: ChecklistResultadoOs[];
}

/** Resultado de item de checklist — o template é do módulo `execucao`/`configuracoes`; aqui só leitura. */
export interface ChecklistResultadoOs {
    id: string;
    itemId: string;
    rotulo: string;
    grupo: string | null;
    estado: ChecklistState;
    observacao: string | null;
    posicaoPneu: string | null;
    valor: string | null;
    anexoId: string | null;
}

export interface AnexoOs {
    id: string;
    kind: AttachmentKind;
    stage: AttachmentStage | null;
    slot: PhotoSlot | null;
    url: string | null;
    thumbnailUrl: string | null;
    nomeArquivo: string;
    contentType: string;
    tamanhoBytes: number;
    legenda: string | null;
    visivelCliente: boolean;
    uploadStatus: UploadStatus;
    quoteItemId: string | null;
    checklistResultId: string | null;
    capturadoEm: string | null;
    enviadoPor: UsuarioResumo | null;
    criadoEm: string;
}

export interface AceiteOs {
    id: string;
    kind: AcceptanceKind;
    metodo: AcceptanceMethod;
    nomeAssinante: string;
    documentoAssinante: string | null;
    vinculo: string | null;
    testemunha: UsuarioResumo | null;
    canalDecisao: DecisionChannel | null;
    /** SHA-256 do conteúdo aceito; a tela mostra os 8 primeiros caracteres. */
    hash: string;
    assinaturaUrl: string | null;
    evidenciaUrl: string | null;
    consentimentoMarketing: boolean | null;
    aceitoEm: string;
}

export interface TentativaContatoOs {
    id: string;
    canal: ContactChannel;
    resultado: ContactResult;
    nota: string | null;
    proximaTentativa: string | null;
    autor: UsuarioResumo | null;
    em: string;
}

export interface NotaOs {
    id: string;
    texto: string;
    visibilidade: NoteVisibility;
    autor: UsuarioResumo | null;
    em: string;
}

/** Item do orçamento vigente — o dono do contrato completo é o módulo `orcamento` (API §8). */
export interface ItemDaOs {
    id: string;
    descricao: string;
    quantidade: number;
    valorTotal: number;
    urgencia: Urgency;
    aprovacao: ApprovalStatus;
    execucao: ExecutionStatus;
    round: number;
    coberroPorGarantia?: boolean;
}

export interface OrcamentoDaOs {
    id: string;
    versao: number;
    status: QuoteStatus;
    total: number;
    validoAte: string | null;
    enviadoEm: string | null;
    decididoEm: string | null;
    roundPendente: boolean;
    estimativa: boolean;
    linkAprovacao: string | null;
}

export interface GarantiaDaOs {
    id: string;
    descricao: string;
    status: WarrantyStatus;
    ate: string | null;
    ateKm: number | null;
}

export interface PagamentoDaOs {
    id: string;
    metodo: string;
    metodoRotulo: string;
    valor: number;
    referencia: string | null;
    em: string;
}

export interface WorkLogAbertoOs {
    id: string;
    usuario: UsuarioResumo | null;
    itemId: string | null;
    itemDescricao: string | null;
    iniciadoEm: string;
    minutosAcumulados: number;
}

export interface PedidoDePecaOs {
    id: string;
    descricao: string;
    quantidade: number;
    urgencia: string;
    status: string;
    statusRotulo: string;
    pedidoEm: string;
}

/**
 * `GET /api/os/{id}`. O documento descreve o conteúdo em prosa ("dados, check-in, quote vigente e
 * versões, itens, work logs abertos, pedidos de peça, anexos, aceites, tentativas de contato,
 * garantias, pagamentos (se Financeiro), acoesPermitidas, transicoesPermitidas, linkPublico"):
 * os nomes abaixo seguem essas palavras. Coleções de outros módulos chegam vazias enquanto eles não
 * existirem — a tela trata ausência como lista vazia.
 */
/**
 * O que `GET /api/os/{id}` devolve de verdade: um objeto ACHATADO, com os campos da OS na raiz e as
 * coleções ao lado. O `OsDetalhe` abaixo é a forma aninhada que as telas consomem, e `aninharDetalhe`
 * converte uma na outra.
 *
 * ── POR QUE EXISTEM AS DUAS FORMAS ──────────────────────────────────────────
 *
 * `API.md` §7 descrevia o detalhe em prosa, sem esquema. Backend e frontend foram escritos em
 * paralelo contra esse texto e chegaram a formas diferentes — exatamente o risco que a falta de
 * esquema cria. Na integração a conversão ficou aqui, num lugar só, em vez de reescrever as sete
 * páginas ou o endpoint já coberto por testes. O esquema foi então fixado em `API.md`.
 *
 * Os campos que o backend ainda não tem vêm nulos ou vazios de propósito: `itens` e `orcamento` são
 * do módulo orçamento, `workLogsAbertos` e `pedidosDePeca` do execução, `pagamentos` do financeiro,
 * e o nome da baia depende de configurações. Cada aba busca o que é dela quando o módulo existir.
 */
export interface OsDetalheApi extends Omit<OsCompleta, "radarSugestaoId" | "responsavel" | "baiaNome" | "garantiaDeOsNumero"> {
    sugestaoRadarId: string | null;
    responsavelId: string | null;
    checkIn: CheckInOs | null;
    anexos: AnexoOs[];
    aceites: AceiteOs[];
    contatos: TentativaContatoOs[];
    notas: NotaOs[];
    garantias: GarantiaDaOs[];
    acoesPermitidas: string[];
    transicoesPermitidas: ServiceOrderStatus[];
    motivosDePendencia: string[];
    linkPublico: string | null;
}

/** Achatado (como a API devolve) → aninhado (como as telas leem). */
export function aninharDetalhe(raw: OsDetalheApi): OsDetalhe {
    const {
        checkIn,
        anexos,
        aceites,
        contatos,
        notas,
        garantias,
        acoesPermitidas,
        transicoesPermitidas,
        linkPublico,
        sugestaoRadarId,
        responsavelId,
        ...resto
    } = raw;
    return {
        os: {
            ...resto,
            radarSugestaoId: sugestaoRadarId ?? null,
            // A API devolve só o id do responsável; o nome sai da lista da equipe, que a tela já carrega.
            responsavel: null,
            baiaNome: null,
            garantiaDeOsNumero: null,
            responsavelId,
        } as OsCompleta & { responsavelId: string | null },
        checkin: checkIn ?? null,
        orcamento: null,
        versoesOrcamento: [],
        itens: [],
        workLogsAbertos: [],
        pedidosDePeca: [],
        anexos: anexos ?? [],
        aceites: aceites ?? [],
        contatos: contatos ?? [],
        notas: notas ?? [],
        garantias: garantias ?? [],
        pagamentos: null,
        acoesPermitidas: acoesPermitidas ?? [],
        transicoesPermitidas: transicoesPermitidas ?? [],
        linkPublico: linkPublico ?? null,
    };
}

export interface OsDetalhe {
    os: OsCompleta;
    checkin: CheckInOs | null;
    orcamento: OrcamentoDaOs | null;
    versoesOrcamento: OrcamentoDaOs[];
    itens: ItemDaOs[];
    workLogsAbertos: WorkLogAbertoOs[];
    pedidosDePeca: PedidoDePecaOs[];
    anexos: AnexoOs[];
    aceites: AceiteOs[];
    contatos: TentativaContatoOs[];
    notas: NotaOs[];
    garantias: GarantiaDaOs[];
    pagamentos: PagamentoDaOs[] | null;
    /** Ações que a interface pode oferecer (`"enviar_orcamento"`, `"cancelar"`…). */
    acoesPermitidas: string[];
    /** Status alcançáveis agora pelo papel do usuário (máquina de estados de DOMINIO §3). */
    transicoesPermitidas: ServiceOrderStatus[];
    linkPublico: string | null;
}

// ── Nova entrada (POST /api/os/entrada) ────────────────────────────────────

export interface FipeNaEntrada {
    codigo: string | null;
    valor: number | null;
    mesReferencia: string | null;
}

export interface VeiculoDaEntrada {
    /** Veículo já cadastrado; com `id` o resto é ignorado pelo backend. */
    id: string | null;
    placa: string | null;
    categoria?: string;
    marca?: string;
    modelo?: string;
    familia?: string;
    anoModelo?: number | null;
    cor?: string | null;
    combustivel?: string | null;
    fipe?: FipeNaEntrada | null;
}

export interface ClienteDaEntrada {
    id: string | null;
    nome?: string;
    telefone?: string;
    temWhatsApp?: boolean;
}

export interface ArquivoDaEntrada {
    arquivoId: string;
    slot?: PhotoSlot;
}

export interface EntradaRequest {
    veiculo: VeiculoDaEntrada;
    cliente: ClienteDaEntrada;
    queixa: string;
    km?: number | null;
    /** 0–8. */
    combustivel?: number | null;
    clienteAguardando?: boolean;
    prazo?: string | null;
    mecanicoId?: string | null;
    prioridade?: ServiceOrderPriority;
    arquivos?: ArquivoDaEntrada[];
    /** Fotos ainda subindo: o backend reserva ids `Pending` e a tela conclui depois. */
    fotosPendentes?: number;
    enviarWhatsApp?: boolean;
    mensagemWhatsApp?: string | null;
    agendamentoId?: string | null;
    /** OS em `Contact` que está sendo convertida (T05). */
    osContatoId?: string | null;
    garantiaOsId?: string | null;
    garantiaItemIds?: string[];
    /** Ignora o 409 `os_aberta_para_veiculo`. */
    criarMesmoAssim?: boolean;
}

export interface MensagemDaEntrada {
    outboxId: string;
    status: string;
    agendadaPara: string | null;
}

export interface EntradaResponse {
    os: OsResumo;
    clienteCriado: boolean;
    veiculoCriado: boolean;
    anexos: string[];
    anexosPendentes: string[];
    linkPublico: string | null;
    mensagem: MensagemDaEntrada | null;
    checkInIncompleto: boolean;
    avisos: string[];
}

/** Corpo do 409 `os_aberta_para_veiculo` (vem em `ApiError.data`). */
export interface OsAbertaParaVeiculo {
    osId: string;
    osNumero: number;
}

export interface ContatoManualRequest {
    clienteId: string;
    veiculoId: string;
    queixa: string;
    /** `Receptionist` | `Sales` — fila de quem vai trabalhar o contato. */
    filaPapel?: string;
    responsavelId?: string;
}

// ── Edição e transições ────────────────────────────────────────────────────

export interface AtualizarOsRequest {
    queixa?: string;
    prioridade?: ServiceOrderPriority;
    clienteAguardando?: boolean;
    baiaId?: string | null;
    notasInternas?: string | null;
    fiscal?: { tipo: FiscalDocumentType; numero?: string | null; emitidaEm?: string | null; url?: string | null } | null;
    rowVersion?: number;
}

export interface TransicaoRequest {
    para: ServiceOrderStatus;
    /** Código do motivo (`cliente_desistiu`, `no_show`, `sem_retorno`…). */
    motivo?: string;
    justificativa?: string;
    /** Dados extra da transição (T04 pede `{data, inicio, minutos, baiaId?, mecanicoId?}`). */
    dados?: Record<string, unknown>;
    rowVersion?: number;
}

export interface TransicaoResponse {
    os: OsResumo;
    historicoId: string;
    eventos: string[];
}

/** Corpo do 409 `transicao_invalida` (vem em `ApiError.data`). */
export interface TransicaoInvalida {
    motivos?: string[];
}

// ── Check-in completo ──────────────────────────────────────────────────────

export interface AvariaPayload {
    zona: string;
    tipo: DamageType;
    severidade: DamageSeverity;
    descricao?: string | null;
    preExistente: boolean;
    anexoId?: string | null;
}

export interface CheckInPayload {
    km?: number | null;
    /** 0–8. */
    combustivel?: number | null;
    itensDeixados?: string | null;
    observacoes?: string | null;
    clientePresente?: boolean;
    avarias?: AvariaPayload[];
    /** `true` zera `CheckInIncomplete`. */
    concluir?: boolean;
    rowVersion?: number;
}

export interface CheckInAceitePayload {
    nomeAssinante: string;
    /** `data:image/png;base64,…`; ausente quando o cliente não está presente. */
    assinaturaBase64?: string | null;
    consentimentoMarketing: boolean;
}

// ── Diagnóstico, notas, contatos, timeline ─────────────────────────────────

export interface DiagnosticoPayload {
    texto: string;
    dtc?: string[];
    diagnosticoJson?: Record<string, unknown> | null;
}

/** IA-01: estrutura a queixa. `fallback:true` = IA indisponível, a tela segue no texto livre. */
export interface DiagnosticoEstruturado {
    sintomas?: string[];
    sistemasProvaveis?: string[];
    hipoteses?: string[];
    verificacoes?: string[];
    urgencia?: Urgency | string;
    perguntas?: string[];
    fallback?: boolean;
}

export interface NotaPayload {
    texto: string;
    visibilidade: NoteVisibility;
}

export interface ContatoPayload {
    canal: ContactChannel;
    resultado: ContactResult;
    nota?: string | null;
    proximaTentativa?: string | null;
}

export interface ContatoCriado {
    contato: TentativaContatoOs;
    /** `"agendar"` quando o resultado é `WantsSchedule`. */
    sugestao?: string | null;
}

export type TimelineKind = "status" | "mensagem" | "aceite" | "foto" | "apontamento" | "nota" | "contato" | "orcamento" | "pagamento" | "garantia";

/**
 * O que a API realmente devolve em `GET /api/os/{id}/timeline` (`TimelineItemDto`).
 *
 * Mesma história do detalhe da OS (ver `aninharDetalhe`): backend e frontend foram escritos em
 * paralelo e chegaram a nomes diferentes. Aqui o estrago era silencioso e passou pela integração
 * inteira: `id` não existe, `quando` virou `em`, `detalhe` virou `descricao`, `autor` é TEXTO e não
 * objeto, e `url` virou `anexoUrl`. Como o componente lia `item.em`, `item.descricao` e
 * `item.autor.nome`, a linha do tempo renderizava SÓ O TÍTULO — sem data, sem autor, sem foto — e
 * ninguém via erro. O sintoma visível era um aviso de chave repetida no React, porque `item.id`
 * vinha `undefined` em todos os itens.
 */
export interface TimelineItemApi {
    tipo: TimelineKind;
    quando: string;
    titulo: string;
    detalhe: string | null;
    autor: string | null;
    estado: string | null;
    referenciaId: string | null;
    url: string | null;
}

export interface TimelineItem {
    /** Derivado: a API não manda id. Ver `adaptarTimeline`. */
    id: string;
    tipo: TimelineKind;
    titulo: string;
    descricao: string | null;
    em: string;
    autor: string | null;
    /** Estado do item quando faz sentido (status da OS, status da mensagem na outbox). */
    estado: string | null;
    estadoRotulo: string | null;
    icone: string | null;
    anexoUrl: string | null;
}

/**
 * Rótulos dos poucos `estado` que a timeline mostra. Ficam aqui, e não em `lib/labels/`, porque este
 * arquivo é importado por todo o módulo `os` e importar o barril de rótulos daqui criaria o mesmo
 * ciclo que já quebrou `roleLabel` na Onda 1. São quatro valores; se virarem muitos, o certo é o
 * backend mandar o rótulo pronto, como faz em todo o resto da API.
 */
const ESTADO_NA_TIMELINE: Record<string, string> = {
    PublicLink: "Assinado pelo link",
    ScreenSignature: "Assinado na tela",
    Refused: "Assinatura recusada",
    Sent: "Entregue",
    Pending: "Na fila",
    Failed: "Falhou",
    Suppressed: "Suprimida",
};

/** Achatado (como a API devolve) → o formato que o componente `Timeline` lê. */
export function adaptarTimeline(itens: TimelineItemApi[]): TimelineItem[] {
    return (itens ?? []).map((i, indice) => ({
        // A API não tem id. `referenciaId` é único DENTRO de um tipo (é o id da linha de origem),
        // mas não entre tipos, então a chave junta os dois. O índice entra só como desempate para o
        // caso de um item sem referência, e nunca sozinho: chave por índice faz o React reaproveitar
        // o nó errado quando a lista reordena, e esta lista reordena a cada evento novo.
        id: i.referenciaId ? `${i.tipo}:${i.referenciaId}` : `${i.tipo}:${i.quando}:${indice}`,
        tipo: i.tipo,
        titulo: i.titulo,
        descricao: i.detalhe ?? null,
        em: i.quando,
        autor: i.autor ?? null,
        estado: i.estado ?? null,
        estadoRotulo: i.estado ? (ESTADO_NA_TIMELINE[i.estado] ?? null) : null,
        icone: null,
        anexoUrl: i.url ?? null,
    }));
}

// ── Anexos ────────────────────────────────────────────────────────────────

export interface AnexoUploadPayload {
    arquivo: File | Blob;
    nome?: string;
    stage: AttachmentStage;
    slot?: PhotoSlot | null;
    legenda?: string | null;
    visivelCliente?: boolean;
    quoteItemId?: string | null;
    checklistResultId?: string | null;
}

export interface AnexosPendentesPayload {
    quantidade: number;
    stage: AttachmentStage;
    slots?: (PhotoSlot | null)[];
}

// ── Entrega ───────────────────────────────────────────────────────────────

export interface ItemDaEntrega {
    quoteItemId: string;
    descricao: string;
    quantidade: number;
    valorTotal: number;
    urgencia: Urgency;
    execucao: ExecutionStatus;
    /** Vem do mecânico; a conferência confirma ou pede justificativa. */
    executado: boolean;
    justificativa: string | null;
}

export interface GarantiaPrevista {
    descricao: string;
    dias: number | null;
    km: number | null;
    ate: string | null;
    ateKm: number | null;
}

export interface AguardandoAssinatura {
    solicitadoEm: string;
    linkPublico: string | null;
    aceite: { id: string; nome: string; aceitoEm: string } | null;
}

export interface EntregaPreConferencia {
    itens: ItemDaEntrega[];
    pertences: string | null;
    kmEntrada: number | null;
    kmSaida: number | null;
    /** Só com o módulo Financeiro ligado. */
    saldo: number | null;
    total: number | null;
    termo: string;
    garantias: GarantiaPrevista[];
    /** `DeliveryDraftJson` — o que já foi preenchido antes de pedir a assinatura. */
    rascunho: Record<string, unknown> | null;
    aguardandoAssinatura: AguardandoAssinatura | null;
    fiscal: OsFiscal | null;
    rowVersion: number;
}

export interface AceiteDaEntrega {
    metodo: AcceptanceMethod;
    nomeAssinante?: string;
    assinaturaBase64?: string | null;
    documento?: string | null;
    vinculo?: string | null;
    /** Aceite já colhido pelo link público: conclui T26 com o rascunho do servidor. */
    aceiteId?: string | null;
}

export interface EntregaRequest {
    kmSaida: number;
    itens: { quoteItemId: string; executado: boolean; justificativa?: string | null }[];
    pertencesConferidos: boolean;
    pagamentos?: { metodo: string; valor: number; referencia?: string | null }[];
    /**
     * Autorização de "pagar depois" (exige G/O/F); `null` quando não se aplica.
     *
     * É um BOOLEANO, e não o objeto `{parcelas, vencimento, observacao}` que o tipo declarava antes:
     * o DTO do backend sempre foi `bool?`, então mandar objeto fazia a desserialização falhar e a
     * entrega virar 400 — defeito que ninguém tinha disparado porque nenhuma tela preenchia o campo.
     * O ACORDO de parcelas (quantidade, vencimentos, observação) é do módulo `financeiro` e vai por
     * `POST /api/financeiro/os/{osId}/pagar-depois`, ANTES de concluir a entrega; a entrega então lê
     * o resultado em `PaidTotal`/`PaymentStatus=Later`, que é o que RN-26 confere. Aqui fica só a
     * autorização para o caminho sem o módulo financeiro.
     */
    pagarDepois?: boolean | null;
    aceite: AceiteDaEntrega;
    fiscal?: { tipo: FiscalDocumentType; numero?: string | null; url?: string | null } | null;
    observacoes?: string | null;
    rowVersion?: number;
}

export interface EntregaResponse {
    os: OsResumo;
    garantias: { id: string; descricao: string; ate: string | null; ateKm: number | null }[];
    comissoes: number;
    mensagens: string[];
    linkPublico: string | null;
    /** `202` com `aceite.metodo="PublicLink"` e sem `aceiteId`: a OS continua `Ready`. */
    aguardandoAssinatura?: boolean;
}

export interface AbrirGarantiaResponse {
    /** `/os/nova?garantia=<osId>&itens=<quoteItemIds>` */
    wizardUrl: string;
}

export interface MensagemAvulsaPayload {
    texto: string;
    /** `"cliente"` ou o id de um contato PJ. */
    destinatario?: string;
    midiaAnexoId?: string | null;
}

/** Item da fila de mensagens da OS (`GET /api/mensagens/fila?entidadeTipo=ServiceOrder&entidadeId=`). */
export interface MensagemDaOs {
    id: string;
    criadaEm: string;
    agendadaPara: string | null;
    destino: string;
    eventKey: string;
    eventRotulo: string;
    status: string;
    statusRotulo: string;
    tentativas: number;
    ultimoErro: string | null;
    enviadaEm: string | null;
}

// ── Público (§7.1) ────────────────────────────────────────────────────────

export interface OficinaPublica {
    nome: string;
    telefone: string | null;
    logoUrl: string | null;
    endereco: string | null;
    horario: string | null;
}

export interface EtapaPublica {
    status: ServiceOrderStatus;
    rotulo: string;
    concluida: boolean;
    atual: boolean;
    em: string | null;
}

export interface FotoPublica {
    url: string;
    legenda: string | null;
    stage: AttachmentStage | null;
}

export interface AcompanhamentoPublico {
    oficina: OficinaPublica;
    os: {
        numero: number;
        status: ServiceOrderStatus;
        statusRotulo: string;
        etapas: EtapaPublica[];
        previsao: string | null;
        queixa: string | null;
        kmEntrada: number | null;
    };
    veiculo: VeiculoResumo;
    fotos: FotoPublica[];
    itensAprovados: { descricao: string; quantidade: number; valorTotal: number | null }[];
    orcamento: { status: QuoteStatus; versao: number; linkAprovacao: string | null } | null;
    termo: { aceitoEm: string | null; url: string | null } | null;
    entrega: { aguardandoAssinatura: boolean; assinadoEm: string | null } | null;
    garantias: { descricao: string; ate: string | null; ateKm: number | null }[];
    pesquisa: { link: string | null } | null;
    podeAtualizarKm: boolean;
    optoutLink: string | null;
    /** A oficina também manda o cliente falar por WhatsApp; a tela monta o wa.me com `oficina.telefone`. */
    cliente?: ClienteResumo | null;
}

export interface TermoDeEntregaPublico {
    termo: string;
    itensExecutados: { descricao: string; quantidade: number }[];
    garantias: GarantiaPrevista[];
    ressalvas: string[];
    kmSaida: number | null;
    nomeSugerido: string | null;
    oficina: OficinaPublica;
}

export interface AceitePublicoPayload {
    nome: string;
    assinaturaBase64?: string | null;
    aceiteTermo: true;
}

export interface AceitePublicoResposta {
    aceiteId: string;
    aceitoEm: string;
}

// ── Apoio de outros módulos (só leitura) ──────────────────────────────────

/** Mínimo do membro da equipe que a OS precisa para o Select de responsável (API §2). */
export interface EquipeResumo {
    id: string;
    nome: string;
    papel: string;
    avatarUrl?: string | null;
    cor?: string | null;
    ativo?: boolean;
}

/** Mínimo da baia para o Select de baia (API §3). */
export interface BaiaResumo {
    id: string;
    nome: string;
    tipo?: string;
    ativa?: boolean;
}

// ── API ───────────────────────────────────────────────────────────────────

const pub = (token: string, sufixo = "") => `/public/os/${encodeURIComponent(token)}${sufixo}`;

export const osApi = {
    listar: (filtro: OsFiltro = {}) =>
        request<Paged<OsResumo>>("/os", {
            query: {
                page: filtro.page,
                pageSize: filtro.pageSize,
                sort: filtro.sort,
                q: filtro.q,
                status: filtro.status,
                mecanicoId: filtro.mecanicoId,
                baiaId: filtro.baiaId,
                origem: filtro.origem,
                de: filtro.de,
                ate: filtro.ate,
                clienteAguardando: filtro.clienteAguardando,
                fechadas: filtro.fechadas,
            },
        }),

    kanban: (filtro: Omit<OsFiltro, "status" | "fechadas" | "page" | "pageSize"> = {}) =>
        request<KanbanResposta>("/os/kanban", {
            query: {
                q: filtro.q,
                mecanicoId: filtro.mecanicoId,
                baiaId: filtro.baiaId,
                origem: filtro.origem,
                de: filtro.de,
                ate: filtro.ate,
                clienteAguardando: filtro.clienteAguardando,
            },
        }),

    obter: (id: string) => request<OsDetalheApi>(`/os/${id}`).then(aninharDetalhe),

    /** Nova entrada (OS-03): tudo numa transação. 409 `os_aberta_para_veiculo` → reenviar com `criarMesmoAssim`. */
    entrada: (body: EntradaRequest) => request<EntradaResponse>("/os/entrada", { method: "POST", body }),

    /** OS em `Contact` criada na mão (T01). */
    contato: (body: ContatoManualRequest) => request<EntradaResponse>("/os/contato", { method: "POST", body }),

    atualizar: (id: string, body: AtualizarOsRequest) => request<OsCompleta>(`/os/${id}`, { method: "PUT", body }),

    /** Máquina de estados (DOMINIO §3). 409 `transicao_invalida` traz `motivos[]` em `ApiError.data`. */
    transicao: (id: string, body: TransicaoRequest) => request<TransicaoResponse>(`/os/${id}/transicao`, { method: "POST", body }),

    atribuir: (id: string, body: { mecanicoId: string | null; baiaId?: string | null }) =>
        request<TransicaoResponse>(`/os/${id}/atribuir`, { method: "POST", body }),

    alterarPrazo: (id: string, body: { prazo: string; motivo: string }) => request<TransicaoResponse>(`/os/${id}/prazo`, { method: "POST", body }),

    checkin: (id: string) => request<CheckInOs>(`/os/${id}/checkin`),
    salvarCheckin: (id: string, body: CheckInPayload) => request<CheckInOs>(`/os/${id}/checkin`, { method: "PUT", body }),
    aceiteCheckin: (id: string, body: CheckInAceitePayload) => request<AceiteOs>(`/os/${id}/checkin/aceite`, { method: "POST", body }),

    diagnostico: (id: string, body: DiagnosticoPayload) => request<OsCompleta>(`/os/${id}/diagnostico`, { method: "POST", body }),
    estruturarDiagnostico: (id: string, texto: string) =>
        request<DiagnosticoEstruturado>(`/os/${id}/diagnostico/estruturar`, { method: "POST", body: { texto } }),

    notas: (id: string) => request<NotaOs[]>(`/os/${id}/notas`),
    criarNota: (id: string, body: NotaPayload) => request<NotaOs>(`/os/${id}/notas`, { method: "POST", body }),

    contatos: (id: string) => request<TentativaContatoOs[]>(`/os/${id}/contatos`),
    registrarContato: (id: string, body: ContatoPayload) => request<ContatoCriado>(`/os/${id}/contatos`, { method: "POST", body }),

    timeline: (id: string) => request<TimelineItemApi[]>(`/os/${id}/timeline`).then(adaptarTimeline),

    /** multipart; o campo do arquivo é `arquivo`, como no upload genérico de API §23. */
    enviarAnexo: (id: string, payload: AnexoUploadPayload) => {
        const form = new FormData();
        form.append("arquivo", payload.arquivo, payload.nome ?? (payload.arquivo instanceof File ? payload.arquivo.name : "foto.jpg"));
        form.append("stage", payload.stage);
        if (payload.slot) form.append("slot", payload.slot);
        if (payload.legenda) form.append("legenda", payload.legenda);
        if (payload.visivelCliente !== undefined) form.append("visivelCliente", String(payload.visivelCliente));
        if (payload.quoteItemId) form.append("quoteItemId", payload.quoteItemId);
        if (payload.checklistResultId) form.append("checklistResultId", payload.checklistResultId);
        return request<AnexoOs>(`/os/${id}/anexos`, { method: "POST", body: form });
    },

    /** Reserva ids `Pending` para fotos que ainda estão subindo (rede ruim no pátio). */
    reservarAnexos: (id: string, body: AnexosPendentesPayload) => request<AnexoOs[]>(`/os/${id}/anexos/pendentes`, { method: "POST", body }),

    /** Conclui um anexo pendente (multipart) ou só edita legenda/visibilidade (JSON). */
    concluirAnexo: (id: string, anexoId: string, arquivo: File | Blob, nome?: string) => {
        const form = new FormData();
        form.append("arquivo", arquivo, nome ?? (arquivo instanceof File ? arquivo.name : "foto.jpg"));
        return request<AnexoOs>(`/os/${id}/anexos/${anexoId}`, { method: "PUT", body: form });
    },
    atualizarAnexo: (id: string, anexoId: string, body: { legenda?: string | null; visivelCliente?: boolean }) =>
        request<AnexoOs>(`/os/${id}/anexos/${anexoId}`, { method: "PUT", body }),
    removerAnexo: (id: string, anexoId: string) => request<void>(`/os/${id}/anexos/${anexoId}`, { method: "DELETE" }),

    entrega: (id: string) => request<EntregaPreConferencia>(`/os/${id}/entrega`),
    /** 202 `{aguardandoAssinatura:true}` quando o método é `PublicLink` sem `aceiteId` (OS fica `Ready`). */
    entregar: (id: string, body: EntregaRequest) => request<EntregaResponse>(`/os/${id}/entrega`, { method: "POST", body }),
    cancelarAssinatura: (id: string) => request<void>(`/os/${id}/entrega/cancelar-assinatura`, { method: "POST" }),

    liberarSemServico: (id: string, motivo?: string) => request<TransicaoResponse>(`/os/${id}/liberar-sem-servico`, { method: "POST", body: { motivo } }),

    abrirGarantia: (id: string, garantiaIds: string[]) => request<AbrirGarantiaResponse>(`/os/${id}/garantia/abrir`, { method: "POST", body: { garantiaIds } }),

    /** HTML pronto para impressão — a tela `/os/:id/imprimir` monta o layout em React e usa isto só como reserva. */
    imprimir: (id: string) => requestBlob(`/os/${id}/imprimir`),

    rotacionarLink: (id: string) => request<{ linkPublico: string }>(`/os/${id}/link/rotacionar`, { method: "POST" }),

    enviarMensagem: (id: string, body: MensagemAvulsaPayload) =>
        request<{ outboxId: string; status: string; agendadaPara: string | null }>(`/os/${id}/mensagem`, { method: "POST", body }),

    /** Aba Mensagens do detalhe: fila filtrada pela OS (API §15; aqui só leitura). */
    mensagens: (id: string) =>
        request<{ items: MensagemDaOs[]; total: number }>("/mensagens/fila", {
            query: { entidadeTipo: "ServiceOrder", entidadeId: id, pageSize: 50 },
        }),

    /**
     * PONTES de leitura (mesmo padrão do `veiculosApi.buscarClientes`): o wizard e o detalhe precisam
     * da lista de mecânicos (API §2) e de baias (API §3), que são de outros módulos. Chamar o endpoint
     * daqui mantém o `os` compilando isolado; falha vira lista vazia (o campo é opcional nas duas telas).
     */
    mecanicos: () =>
        request<Paged<EquipeResumo>>("/equipe", { query: { papel: "Mechanic", ativo: true, pageSize: 100 } }).catch(() => ({
            items: [] as EquipeResumo[],
            total: 0,
            page: 1,
            pageSize: 100,
        })),

    baias: () => request<BaiaResumo[]>("/configuracoes/baias").catch(() => [] as BaiaResumo[]),

    /** Acompanhamento público (§7.1) — sem sessão; `noRefresh` evita tentar renovar token que não existe. */
    publico: {
        obter: (token: string) => request<AcompanhamentoPublico>(pub(token), { noRefresh: true }),
        atualizarKm: (token: string, km: number) =>
            request<{ ok: boolean; aviso: string | null }>(pub(token, "/km"), { method: "POST", body: { km }, noRefresh: true }),
        termoDeEntrega: (token: string) => request<TermoDeEntregaPublico>(pub(token, "/entrega"), { noRefresh: true }),
        assinarEntrega: (token: string, body: AceitePublicoPayload) =>
            request<AceitePublicoResposta>(pub(token, "/entrega/aceite"), { method: "POST", body, noRefresh: true }),
        anexoUrl: (token: string, anexoId: string) => `/api${pub(token, `/anexos/${anexoId}`)}`,
    },
};

/** Chaves do TanStack Query do módulo (CONTEXTO §5.2): sempre ["os", tenantId, ...]. */
export const osKeys = {
    todas: (tenantId: string | null | undefined) => ["os", tenantId ?? null] as const,
    lista: (tenantId: string | null | undefined, filtro: OsFiltro) => ["os", tenantId ?? null, "lista", filtro] as const,
    kanban: (tenantId: string | null | undefined, filtro: Record<string, unknown>) => ["os", tenantId ?? null, "kanban", filtro] as const,
    detalhe: (tenantId: string | null | undefined, id: string) => ["os", tenantId ?? null, "detalhe", id] as const,
    checkin: (tenantId: string | null | undefined, id: string) => ["os", tenantId ?? null, "checkin", id] as const,
    timeline: (tenantId: string | null | undefined, id: string) => ["os", tenantId ?? null, "timeline", id] as const,
    notas: (tenantId: string | null | undefined, id: string) => ["os", tenantId ?? null, "notas", id] as const,
    contatos: (tenantId: string | null | undefined, id: string) => ["os", tenantId ?? null, "contatos", id] as const,
    entrega: (tenantId: string | null | undefined, id: string) => ["os", tenantId ?? null, "entrega", id] as const,
    mensagens: (tenantId: string | null | undefined, id: string) => ["os", tenantId ?? null, "mensagens", id] as const,
    mecanicos: (tenantId: string | null | undefined) => ["os", tenantId ?? null, "mecanicos"] as const,
    baias: (tenantId: string | null | undefined) => ["os", tenantId ?? null, "baias"] as const,
    /** Páginas públicas não têm tenant na sessão: a chave é só o token. */
    publico: (token: string) => ["os-publico", token] as const,
    publicoEntrega: (token: string) => ["os-publico", token, "entrega"] as const,
};
