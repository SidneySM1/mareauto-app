// Orçamento (API.md §8) e aprovação pública (§8.1). Toda chamada HTTP do módulo mora aqui; páginas e
// componentes só usam `orcamentoApi`. O integrador registra em `lib/api/index.ts` como `orcamento`.
//
// Contrato VINCULANTE: rotas, nomes de campo e formatos vêm de API.md §8 — o backend é escrito contra
// o mesmo documento. Os nomes `orcamento`, `versoesOrcamento` e `itens` são os MESMOS que o detalhe da
// OS usa (`aninharDetalhe` em `lib/api/os.ts`), então a aba e o resumo da OS leem a mesma forma.
import { request } from "./client";
import type {
    ApprovalStatus,
    BlockReason,
    DecisionChannel,
    ExecutionStatus,
    PartSourcing,
    QuoteItemSource,
    QuoteItemType,
    QuoteRejectionReason,
    QuoteStatus,
    ServiceOrderStatus,
    Urgency,
} from "./types";

// ── Leitura ────────────────────────────────────────────────────────────────

export interface TotaisDoOrcamento {
    maoDeObra: number;
    pecas: number;
    taxas: number;
    terceiros: number;
    descontos: number;
    total: number;
    /** Soma dos itens aprovados — é o que a OS cobra (RN-12). */
    aprovado: number;
    /** Quantidade × preço antes de qualquer desconto. */
    bruto: number;
    percentualDesconto: number;
    /** O limite que VALE para quem está olhando: o maior entre o da oficina e o do nível (NIVEIS §3.3). */
    limiteDescontoPercent: number;
    descontoAcimaDoLimite: boolean;
    /** O limite geral de Configurações, para a tela poder dizer o que mudou. */
    limiteDescontoDaOficina: number;
    /** Limite do nível de quem está olhando; `null` = o nível não amplia nada. */
    limiteDescontoDoNivel: number | null;
    /** `"oficina"` ou `"nivel"`: de onde veio o limite efetivo. */
    limiteDescontoFonte: "oficina" | "nivel";
}

/**
 * Desconto que o NÍVEL DO CLIENTE sugere (NIVEIS §1.4). É sugestão, nunca aplicação automática, e o
 * MAIOR VENCE: o desconto manual da OS continua valendo quando for maior.
 */
export interface DescontoDoNivel {
    /** Percentual do nível; 0 = o nível não concede desconto (ou o módulo está desligado). */
    percentual: number;
    /** `"degrau"` ou `"vip"` — qual das duas marcas venceu o melhor-dos-dois. */
    fonte: "degrau" | "vip" | null;
    /** Como a tela escreve a fonte ("nível do cliente", "Cliente+"). */
    fonteRotulo: string | null;
    /** Desconto efetivo já aplicado no orçamento. */
    percentualAtual: number;
    /** O que valeria ao aplicar: o maior entre o do nível e o manual. */
    percentualEfetivo: number;
    /** O manual já é maior ou igual — aplicar não mudaria nada. */
    jaAtendido: boolean;
}

/** Uma linha do orçamento como a tela interna a vê (API §8). */
export interface ItemDoOrcamento {
    id: string;
    round: number;
    tipo: QuoteItemType;
    tipoRotulo: string;
    origem: QuoteItemSource;
    origemRotulo: string;
    descricao: string;
    explicacao: string | null;
    quantidade: number;
    precoUnitario: number;
    desconto: number;
    total: number;
    minutos: number | null;
    urgencia: Urgency;
    urgenciaRotulo: string;
    aprovacao: ApprovalStatus;
    aprovacaoRotulo: string;
    aprovadoEm: string | null;
    segurancaConfirmada: boolean;
    execucao: ExecutionStatus;
    execucaoRotulo: string;
    motivoBloqueio: BlockReason | null;
    motivoBloqueioRotulo: string | null;
    motivoNaoExecutado: string | null;
    concluidoEm: string | null;
    origemPeca: PartSourcing | null;
    origemPecaRotulo: string | null;
    servicoId: string | null;
    pecaId: string | null;
    kitId: string | null;
    fornecedorId: string | null;
    fornecedorNome: string | null;
    /** `null` sem `catalogo.ver_custo_peca`: o mecânico vê preço, nunca margem (RN-10). */
    custo: number | null;
    previsaoRetorno: string | null;
    executorId: string | null;
    garantiaDias: number | null;
    garantiaKm: number | null;
    cobertoPorGarantia: boolean;
    fotos: number;
    rowVersion: number | null;
}

export interface OrcamentoDaOs {
    id: string;
    versao: number;
    status: QuoteStatus;
    statusRotulo: string;
    estimativa: boolean;
    round: number;
    total: number;
    totalAprovado: number;
    validoAte: string | null;
    enviadoEm: string | null;
    decididoEm: string | null;
    canalDecisao: DecisionChannel | null;
    canalDecisaoRotulo: string | null;
    motivoRecusa: QuoteRejectionReason | null;
    motivoRecusaRotulo: string | null;
    observacaoRecusa: string | null;
    lembreteEnviadoEm: string | null;
    roundPendente: boolean;
    vencido: boolean;
    observacoes: string | null;
    linkAprovacao: string | null;
    criadoEm: string;
    rowVersion: number | null;
}

/** `GET /api/os/{osId}/orcamento`. */
export interface OrcamentoResposta {
    orcamento: OrcamentoDaOs | null;
    versoesOrcamento: OrcamentoDaOs[];
    itens: ItemDoOrcamento[];
    totais: TotaisDoOrcamento;
    statusOs: ServiceOrderStatus;
    statusOsRotulo: string;
    podeEditar: boolean;
    podeEnviar: boolean;
    temRoundPendente: boolean;
    validadePadraoDias: number;
    validadesSugeridas: number[];
    /** `DepositPercentForParts`: 0 = a oficina não pede sinal (ORC-07). */
    sinalPercentual: number;
    osRowVersion: number | null;
    /** Sugestão do nível do cliente; ausente nas versões em leitura (histórico não recebe desconto novo). */
    descontoDoNivel?: DescontoDoNivel | null;
}

export interface ItensCriadosResposta {
    itens: ItemDoOrcamento[];
    totais: TotaisDoOrcamento;
    quoteRowVersion: number | null;
    descontoDoNivel?: DescontoDoNivel | null;
    /** "O desconto já aplicado é maior que o do nível": é a regra funcionando, não erro. */
    aviso?: string | null;
}

export interface MensagemEnfileirada {
    outboxId: string | null;
    status: string;
}

export interface EnvioResposta {
    quote: OrcamentoDaOs;
    linkAprovacao: string;
    mensagem: MensagemEnfileirada | null;
    transicao: string | null;
    statusOs: ServiceOrderStatus;
    statusOsRotulo: string;
}

export interface DecisaoResposta {
    resultado: QuoteStatus;
    resultadoRotulo: string;
    totalAprovado: number;
    quote: OrcamentoDaOs;
    itens: ItemDoOrcamento[];
    totais: TotaisDoOrcamento;
    statusOs: ServiceOrderStatus;
    statusOsRotulo: string;
    transicao: string | null;
    aceiteId: string | null;
    hash: string | null;
    eventos: string[];
}

export interface ItemSugerido {
    tipo: "servico" | "peca";
    descricao: string;
    catalogoId: string | null;
    codigo: string | null;
    quantidade: number;
    /** Vem do catálogo; `null` em item livre (a IA não informa preço — IA.md §5). */
    precoUnitario: number | null;
    minutos: number | null;
    urgencia: Urgency;
    urgenciaRotulo: string;
    justificativa: string | null;
}

export interface SugestaoResposta {
    itens: ItemSugerido[];
    observacoes: string | null;
    /** `true` quando a lista veio da busca no catálogo, não da IA. */
    fallback: boolean;
    motivo: string | null;
}

// ── Escrita ────────────────────────────────────────────────────────────────

export interface NovoItemInput {
    tipo?: QuoteItemType;
    servicoId?: string | null;
    pecaId?: string | null;
    kitId?: string | null;
    descricao?: string | null;
    quantidade?: number;
    precoUnitario?: number | null;
    minutos?: number | null;
    urgencia?: Urgency;
    explicacao?: string | null;
    origemPeca?: PartSourcing | null;
    fornecedorId?: string | null;
    custo?: number | null;
    previsaoRetorno?: string | null;
    salvarNoCatalogo?: boolean;
    origem?: QuoteItemSource;
    cobertoPorGarantia?: boolean;
    rowVersion?: number | null;
}

export interface EditarItemInput {
    quantidade?: number | null;
    precoUnitario?: number | null;
    desconto?: number | null;
    urgencia?: Urgency;
    explicacao?: string | null;
    descricao?: string | null;
    minutos?: number | null;
    origemPeca?: PartSourcing | null;
    fornecedorId?: string | null;
    custo?: number | null;
    previsaoRetorno?: string | null;
    executorId?: string | null;
    garantiaDias?: number | null;
    garantiaKm?: number | null;
    rowVersion?: number | null;
}

export interface DescontoInput {
    tipo: "percentual" | "valor";
    valor: number;
    rowVersion?: number | null;
}

export interface EnviarInput {
    validadeDias?: number;
    destinatario?: { telefone?: string | null; contatoId?: string | null };
    mensagem?: string | null;
    rowVersion?: number | null;
}

export interface DecisaoItemInput {
    itemId: string;
    status: ApprovalStatus;
    confirmacaoSeguranca?: boolean;
}

export interface AprovacaoManualInput {
    decisoes: DecisaoItemInput[];
    canal: DecisionChannel;
    nomeAprovador: string;
    evidenciaAnexoId?: string | null;
    motivoRecusa?: QuoteRejectionReason | null;
    observacaoRecusa?: string | null;
    rowVersion?: number | null;
}

export interface AprovacaoNoBalcaoInput {
    decisoes: DecisaoItemInput[];
    confirmacaoSegurancaItens?: string[];
    nome: string;
    aceiteTermo: boolean;
    assinaturaBase64?: string | null;
    motivoRecusaTotal?: QuoteRejectionReason | null;
    observacaoRecusa?: string | null;
    rowVersion?: number | null;
}

// ── Público (API §8.1) ─────────────────────────────────────────────────────

export interface ItemPublico {
    id: string;
    descricao: string;
    explicacao: string | null;
    quantidade: number;
    precoUnitario: number;
    total: number;
    urgencia: Urgency;
    urgenciaRotulo: string;
    aprovacao: ApprovalStatus;
    aprovacaoRotulo: string;
    round: number;
    /** Já decidido (ou de um round ainda não enviado): aparece em leitura. */
    bloqueadoParaDecisao: boolean;
    fotos: string[];
}

export interface GruposPublicos {
    recomendadoAgora: ItemPublico[];
    podeEsperar: ItemPublico[];
}

export interface TotaisPublicos {
    total: number;
    aprovado: number;
    /** Soma dos itens que o cliente ainda pode escolher. */
    selecionavel: number;
    descontos: number;
}

export interface QuotePublica {
    versao: number;
    status: QuoteStatus;
    statusRotulo: string;
    validaAte: string | null;
    estimativa: boolean;
    round: number;
    grupos: GruposPublicos;
    totais: TotaisPublicos;
}

export interface SinalPublico {
    percentual: number;
    valor: number;
    pixCopiaECola: string | null;
    pixQrSvg: string | null;
}

export interface OficinaPublicaOrcamento {
    nome: string;
    telefone: string | null;
    logoUrl: string | null;
    endereco: string | null;
}

export interface VeiculoPublicoOrcamento {
    marca: string;
    modelo: string;
    versao: string | null;
    ano: number | null;
    placaFormatada: string | null;
    imagemUrl: string | null;
    logoUrl: string | null;
}

export interface MotivoRecusaOpcao {
    id: QuoteRejectionReason;
    rotulo: string;
}

export interface OrcamentoPublico {
    /** `aberto` | `respondido` | `expirado` | `cancelado`. */
    estado: string;
    oficina: OficinaPublicaOrcamento;
    veiculo: VeiculoPublicoOrcamento | null;
    osNumero: number;
    quote: QuotePublica | null;
    fotos: { url: string; legenda: string | null }[];
    sinal: SinalPublico | null;
    nomeSugerido: string | null;
    consentimentoTexto: string;
    textoConfirmacaoSeguranca: string;
    motivosDeRecusa: MotivoRecusaOpcao[];
    podePedirAtualizacao: boolean;
    telefoneOficina: string | null;
    respondidoEm: string | null;
}

export interface DecidirPublicoInput {
    decisoes: DecisaoItemInput[];
    confirmacaoSegurancaItens?: string[];
    nome: string;
    aceiteTermo: boolean;
    motivoRecusaTotal?: QuoteRejectionReason | null;
    observacaoRecusa?: string | null;
}

export interface DecidirPublicoResposta {
    resultado: string;
    resultadoRotulo: string;
    totalAprovado: number;
    previsao: string | null;
    redirect: string;
}

// ── Chaves do TanStack Query ───────────────────────────────────────────────

export const orcamentoKeys = {
    todos: (tenantId: string | null | undefined) => ["orcamento", tenantId ?? null] as const,
    daOs: (tenantId: string | null | undefined, osId: string) => ["orcamento", tenantId ?? null, osId] as const,
    versao: (tenantId: string | null | undefined, osId: string, versao: number) => ["orcamento", tenantId ?? null, osId, "versao", versao] as const,
    sugestoes: (tenantId: string | null | undefined, osId: string) => ["orcamento", tenantId ?? null, osId, "sugestoes"] as const,
    /** Rota pública: a chave não tem tenant (não há sessão). */
    publico: (token: string) => ["orcamento", "publico", token] as const,
};

// ── API ────────────────────────────────────────────────────────────────────

const base = (osId: string) => `/os/${osId}/orcamento`;

export const orcamentoApi = {
    obter: (osId: string, signal?: AbortSignal) => request<OrcamentoResposta>(base(osId), { signal }),

    obterVersao: (osId: string, versao: number) => request<OrcamentoResposta>(`${base(osId)}/versoes/${versao}`),

    criar: (osId: string, estimativa = false) => request<OrcamentoDaOs>(base(osId), { method: "POST", body: { estimativa } }),

    itens: {
        adicionar: (osId: string, body: NovoItemInput) => request<ItensCriadosResposta>(`${base(osId)}/itens`, { method: "POST", body }),
        atualizar: (osId: string, itemId: string, body: EditarItemInput) =>
            request<ItensCriadosResposta>(`${base(osId)}/itens/${itemId}`, { method: "PUT", body }),
        remover: (osId: string, itemId: string, rowVersion?: number | null) =>
            request<ItensCriadosResposta>(`${base(osId)}/itens/${itemId}`, {
                method: "DELETE",
                query: { rowVersion: rowVersion ?? undefined },
            }),
        /** ORC-06: "Retornou do terceiro" — o item vai a Feito e desbloqueia. */
        terceiroRetornou: (osId: string, itemId: string) => request<ItemDoOrcamento>(`${base(osId)}/itens/${itemId}/terceiro/retornou`, { method: "POST" }),
    },

    desconto: (osId: string, body: DescontoInput) => request<ItensCriadosResposta>(`${base(osId)}/desconto`, { method: "PUT", body }),

    /**
     * NIVEIS §1.4 — aplica o desconto que o nível do cliente sugere. O servidor aplica o MAIOR entre
     * ele e o desconto manual: com o manual maior, a resposta volta com `aviso` e nada muda.
     */
    descontoDoNivel: (osId: string, rowVersion?: number | null) =>
        request<ItensCriadosResposta>(`${base(osId)}/desconto/do-nivel`, { method: "PUT", body: { rowVersion } }),

    enviar: (osId: string, body: EnviarInput) => request<EnvioResposta>(`${base(osId)}/enviar`, { method: "POST", body }),

    /** RN-14: manda ao cliente os itens pendentes do round atual, pelo mesmo link. */
    enviarRound: (osId: string, body: EnviarInput = {}) => request<EnvioResposta>(`${base(osId)}/round/enviar`, { method: "POST", body }),

    novaVersao: (osId: string, rowVersion?: number | null) => request<OrcamentoDaOs>(`${base(osId)}/nova-versao`, { method: "POST", body: { rowVersion } }),

    renovarValidade: (osId: string, dias: number, rowVersion?: number | null) =>
        request<OrcamentoDaOs>(`${base(osId)}/renovar-validade`, { method: "POST", body: { dias, rowVersion } }),

    aprovacaoManual: (osId: string, body: AprovacaoManualInput) => request<DecisaoResposta>(`${base(osId)}/aprovacao-manual`, { method: "POST", body }),

    aprovarNoBalcao: (osId: string, body: AprovacaoNoBalcaoInput) => request<DecisaoResposta>(`${base(osId)}/aprovar-no-balcao`, { method: "POST", body }),

    /** T09: estimativa pré-aprovada confirmada na entrada do veículo (ORC-05). */
    confirmarEstimativa: (osId: string, rowVersion?: number | null) =>
        request<DecisaoResposta>(`${base(osId)}/estimativa/confirmar`, { method: "POST", body: { rowVersion } }),

    // IA-02 vive em `iaApi.itensDeOrcamento` (API §14.1), que confere o `catalogoId` contra o
    // catálogo do tenant. A rota que existia aqui gravava `AiCallLog` duas vezes.

    publico: {
        obter: (token: string, signal?: AbortSignal) => request<OrcamentoPublico>(`/public/os/${token}/orcamento`, { signal }),
        decidir: (token: string, body: DecidirPublicoInput) =>
            request<DecidirPublicoResposta>(`/public/os/${token}/orcamento/decidir`, { method: "POST", body }),
        pedirAtualizacao: (token: string) => request<{ ok: boolean; mensagem: string }>(`/public/os/${token}/orcamento/pedir-atualizacao`, { method: "POST" }),
    },
};
