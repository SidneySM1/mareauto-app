// Financeiro (API.md §18): o painel do dia, A receber, Comissões, a aba Financeiro da OS e o passo
// Pagamento da entrega. Toda chamada HTTP do módulo mora aqui; páginas e componentes só usam
// `financeiroApi`. O integrador registra em `lib/api/index.ts` como `financeiro`.
//
// MÓDULO OPCIONAL: com a flag `FinanceEnabled` desligada toda rota responde
// `403 { code: "modulo_desligado" }`. As telas checam `useModuleEnabled("financeiro")` ANTES de
// consultar, então esse 403 só aparece numa corrida (alguém desligou o módulo com a tela aberta).
//
// Contrato VINCULANTE: nomes de rota e de campo vêm de API.md §18 — o backend é escrito contra o
// mesmo documento. Duas rotas são ACRÉSCIMO deste módulo, documentadas no relatório do agente:
// `POST /api/financeiro/receber/{id}/cancelar` (sem ele um acordo errado fica para sempre no painel
// e a OS nunca sai de `Later`) e o campo `quantidade`/`primeiroVencimento` em `pagar-depois`, que é
// o que o passo Pagamento manda em vez de montar as parcelas no cliente.
import { request } from "./client";
import type { PageParams } from "./client";
import type {
    CommissionStatus,
    PaymentChargeStatus,
    PaymentKind,
    PaymentMethod,
    PaymentProvider,
    PaymentRecordStatus,
    PaymentStatus,
    ReceivableStatus,
    ServiceOrderStatus,
    UserRole,
} from "./types";

// ── Tipos de resposta ──────────────────────────────────────────────────────

export interface PagamentoItem {
    id: string;
    osId: string;
    tipo: PaymentKind;
    tipoRotulo: string;
    metodo: PaymentMethod;
    metodoRotulo: string;
    valor: number;
    parcelas: number;
    taxaPercent: number | null;
    taxa: number | null;
    /** O que entra na conta da oficina (`valor − taxa`). */
    liquido: number;
    troco: number | null;
    pagoEm: string;
    referencia: string | null;
    status: PaymentRecordStatus;
    statusRotulo: string;
    recebidoPorId: string | null;
    recebidoPor: string | null;
    observacao: string | null;
    parcelaId: string | null;
    /** Ainda soma no total pago (não estornada nem cancelada). */
    conta: boolean;
    podeEstornar: boolean;
    /** Comprovante anexado, quando houve (pagamento externo). */
    comprovanteUrl: string | null;
    /** Cobrança PIX que gerou a baixa automática; null no balcão. */
    cobrancaId: string | null;
}

export interface ParcelaItem {
    id: string;
    osId: string;
    osNumero: number;
    clienteId: string;
    cliente: string;
    /** null para quem não tem `clientes.telefone_completo`. */
    telefone: string | null;
    telefoneMascarado: string;
    numero: number;
    total: number;
    /** "2 de 3" ou "única". */
    rotulo: string;
    /** `YYYY-MM-DD`. */
    vencimento: string;
    valor: number;
    pago: number;
    saldo: number;
    status: ReceivableStatus;
    statusRotulo: string;
    /** Negativo enquanto não vence; positivo = dias de atraso. */
    diasDeAtraso: number;
    /** "vence em 9 dias", "venceu há 3 dias". */
    vencimentoRotulo: string;
    avisosEnviados: number;
    ultimoAvisoEm: string | null;
    podeCobrar: boolean;
    autorizadoPorId: string | null;
    autorizadoPor: string | null;
    observacao: string | null;
    /** `xmin` para as ações de edição; null fora do PostgreSQL. */
    rowVersion: number | null;
}

export interface ReceberResposta {
    items: ParcelaItem[];
    total: number;
    page: number;
    pageSize: number;
    totalEmAberto: number;
    totalVencido: number;
    vencidas: number;
}

export interface FinanceiroDaOs {
    osId: string;
    numero: number;
    statusDaOs: ServiceOrderStatus;
    total: number;
    pago: number;
    saldo: number;
    situacao: PaymentStatus;
    situacaoRotulo: string;
    pagamentos: PagamentoItem[];
    parcelas: ParcelaItem[];
    /** `DepositPercentForParts`; 0 = a oficina não pede sinal. */
    sinalPercent: number;
    /** Quanto falta de sinal; 0 quando não se aplica ou já foi pago. */
    sinalValor: number;
    /** BR Code do SALDO. null sem PIX configurado — a forma PIX então não aparece. */
    pixCopiaECola: string | null;
    /** SVG pronto do QR (desenhado no backend). null sem PIX configurado. */
    pixQrSvg: string | null;
    podePagarDepois: boolean;
    podeReceber: boolean;
    maxParcelasCartao: number;
    comissoes: number;
    /** O que a oficina configurou em Integrações › Pagamentos online. */
    pixProvedor: PaymentProvider;
    /**
     * Há intermediário (Asaas/Stripe) configurado: é o que faz a opção "Cobrar" aparecer, com baixa
     * automática. `false` deixa só o QR estático do PIX (baixa manual) e o pagamento externo.
     */
    pixAutomatico: boolean;
    /** Cobrança aberta desta OS — a tela reabre em vez de emitir outra. */
    cobranca: Cobranca | null;
    /**
     * Meios que o intermediário cobra e a oficina habilitou. Vazio sem intermediário — a tela então
     * só registra o que entrou por fora.
     */
    meiosDeCobranca: PaymentMethod[];
    /** Teto de parcelas do cartão configurado pela oficina. */
    maxParcelasCobranca: number;
    /** A oficina deixa o cliente escolher o meio na página do provedor (link por WhatsApp). */
    permiteClienteEscolher: boolean;
}

/** Uma cobrança emitida num intermediário: PIX, cartão, boleto ou link aberto (FIN-09). */
export interface Cobranca {
    id: string;
    provedor: PaymentProvider;
    provedorRotulo: string;
    situacao: PaymentChargeStatus;
    situacaoRotulo: string;
    valor: number;
    /** BR Code do PIX ou linha digitável do boleto — o que se cola no app do banco. */
    copiaECola: string | null;
    /** PNG do QR em base64, quando o provedor manda imagem (Asaas). */
    qrImagemBase64: string | null;
    txId: string | null;
    expiraEm: string | null;
    pagoEm: string | null;
    /** Recebimento gerado pela baixa automática. */
    pagamentoId: string | null;
    /** Meio pedido; `null` = o cliente escolhe. Depois de pago, o meio que ele usou. */
    metodo: PaymentMethod | null;
    metodoRotulo: string | null;
    parcelas: number;
    /** Página do provedor onde o cliente paga — é o link que vai por WhatsApp. */
    checkoutUrl: string | null;
    /** O que o provedor diz que vai cair na conta (bruto − tarifa dele), quando informa. */
    valorLiquido: number | null;
}

export interface RecebidoPorForma {
    metodo: PaymentMethod;
    metodoRotulo: string;
    bruto: number;
    liquido: number;
    quantidade: number;
}

export interface OsProntaSemPagamento {
    osId: string;
    numero: number;
    cliente: string;
    total: number;
    saldo: number;
    prontaEm: string | null;
}

export interface ResumoFinanceiro {
    /** `YYYY-MM-DD` no fuso da oficina. */
    data: string;
    recebidoBruto: number;
    recebidoLiquido: number;
    estornado: number;
    porForma: RecebidoPorForma[];
    aReceber: number;
    vencido: number;
    parcelasVencidas: number;
    prontasSemPagamento: OsProntaSemPagamento[];
    comissoesPendentes: number;
}

export interface ComissaoItem {
    id: string;
    usuarioId: string;
    mecanico: string;
    osId: string;
    osNumero: number;
    itemId: string | null;
    descricao: string;
    base: number;
    percent: number;
    valor: number;
    periodo: string;
    status: CommissionStatus;
    statusRotulo: string;
    entregueEm: string | null;
    pagoEm: string | null;
}

export interface ComissaoPorMecanico {
    usuarioId: string;
    nome: string;
    /** Papel, para a tarja pequena ao lado do nome. */
    papel: UserRole;
    papelRotulo: string;
    /** Nível ATUAL da pessoa (NIVEIS §3.1); `null` sem módulo ou sem nível. */
    nivelNome: string | null;
    /**
     * Pontos percentuais que o nível ATUAL soma à comissão (NIVEIS §3.3). A linha de comissão guarda
     * o percentual do dia da ENTREGA, que é o que vale para pagar; este número existe para a tela
     * conseguir explicar um percentual maior que o do catálogo.
     */
    acrescimoDoNivelPercentual: number | null;
    itens: number;
    base: number;
    total: number;
    pendente: number;
    aprovado: number;
    pago: number;
}

export interface ComissoesResposta {
    /** `AAAA-MM`. */
    periodo: string;
    /** "dezembro de 2026". */
    periodoRotulo: string;
    items: ComissaoItem[];
    porMecanico: ComissaoPorMecanico[];
    total: number;
    pendente: number;
    aprovado: number;
    pago: number;
    /** `CommissionEnabled` (exige Financeiro): desligada, a tela explica em vez de mostrar zero. */
    comissaoLigada: boolean;
    /** Mecânico vê só as próprias — o recorte é do servidor. */
    somenteProprias: boolean;
    podeFechar: boolean;
}

export interface FechamentoResposta {
    periodo: string;
    status: CommissionStatus;
    statusRotulo: string;
    afetadas: number;
}

// ── Filtros e payloads ─────────────────────────────────────────────────────

export interface ReceberFiltro extends PageParams {
    /** Uma ou várias situações (vira `status=Pending,Overdue`). */
    status?: ReceivableStatus[] | null;
    /** `YYYY-MM-DD`: só o que vence até esta data. */
    vencidasAte?: string | null;
    clienteId?: string | null;
    osId?: string | null;
}

export interface PagamentoPayload {
    /** "Advance" = sinal; "Settlement" = saldo/parcela. */
    tipo: PaymentKind;
    metodo: PaymentMethod;
    valor: number;
    /** Só no crédito (1–12). */
    parcelas?: number | null;
    taxaPercent?: number | null;
    referencia?: string | null;
    /** Dinheiro: fica registrado e não abate o saldo. */
    troco?: number | null;
    observacao?: string | null;
    /**
     * Comprovante do pagamento externo, já enviado por `POST /api/arquivos`. Opcional: o dinheiro
     * entrou por fora do sistema e fica registrado com ou sem o papel.
     */
    comprovanteChave?: string | null;
}

export interface PagarDepoisPayload {
    /** Parcelas explícitas; some com `quantidade`. */
    parcelas?: { vencimento: string; valor: number }[] | null;
    /** O servidor divide o saldo (1–24) — é o que o passo Pagamento manda. */
    quantidade?: number | null;
    /** `YYYY-MM-DD`; sem ele, 30 dias a partir de hoje. */
    primeiroVencimento?: string | null;
    observacao?: string | null;
}

export interface QuitarPayload {
    metodo: PaymentMethod;
    /** Sem valor, quita o saldo inteiro da parcela. */
    valor?: number | null;
    referencia?: string | null;
    rowVersion?: number | null;
}

// ── Cliente ────────────────────────────────────────────────────────────────

export const financeiroApi = {
    /** Resumo do dia; sem `data`, hoje no fuso da oficina. */
    resumo: (data?: string | null) => request<ResumoFinanceiro>("/financeiro/resumo", { query: { data } }),

    /**
     * Situação financeira de uma OS, com o PIX do saldo. Aceita `financeiro.ver` OU `os.entregar`
     * (API §18): é por isso que a Recepção mostra o QR no balcão sem ter o painel.
     */
    daOs: (osId: string) => request<FinanceiroDaOs>(`/financeiro/os/${osId}`),

    registrarPagamento: (osId: string, dados: PagamentoPayload) => request<PagamentoItem>(`/financeiro/os/${osId}/pagamentos`, { method: "POST", body: dados }),

    /**
     * Emite a cobrança no intermediário configurado (FIN-09): PIX, cartão (com parcelas), boleto —
     * ou `metodo: null` para o cliente escolher na página do provedor. Reaproveita a cobrança aberta
     * de mesmo valor, meio e parcelas em vez de emitir outra: duas cobranças do mesmo saldo é o
     * cliente pagando duas vezes.
     */
    criarCobranca: (osId: string, valor: number, metodo: PaymentMethod | null = "Pix", parcelas = 1) =>
        request<Cobranca>(`/financeiro/os/${osId}/cobranca`, { method: "POST", body: { valor, metodo, parcelas } }),

    /** Situação agora, consultando o provedor quando ainda está pendente (a tela chama em laço). */
    verCobranca: (cobrancaId: string) => request<Cobranca>(`/financeiro/cobrancas/${cobrancaId}`),

    /** O cliente pagou de outra forma: fecha a cobrança aqui. */
    cancelarCobranca: (cobrancaId: string) => request<void>(`/financeiro/cobrancas/${cobrancaId}/cancelar`, { method: "POST" }),

    /** Estorno com motivo obrigatório (Gerente, Dono ou Financeiro). */
    estornar: (pagamentoId: string, motivo: string) =>
        request<PagamentoItem>(`/financeiro/pagamentos/${pagamentoId}/estornar`, { method: "POST", body: { motivo } }),

    /** Cria o acordo e deixa a OS em `Later`, que é o que libera a entrega (RN-26). Idempotente. */
    pagarDepois: (osId: string, dados: PagarDepoisPayload) => request<ParcelaItem[]>(`/financeiro/os/${osId}/pagar-depois`, { method: "POST", body: dados }),

    listarParcelas: (filtro: ReceberFiltro = {}) =>
        request<ReceberResposta>("/financeiro/receber", {
            query: {
                status: filtro.status?.length ? filtro.status.join(",") : undefined,
                vencidasAte: filtro.vencidasAte,
                clienteId: filtro.clienteId,
                osId: filtro.osId,
                q: filtro.q,
                page: filtro.page,
                pageSize: filtro.pageSize,
            },
        }),

    quitar: (parcelaId: string, dados: QuitarPayload) => request<ParcelaItem>(`/financeiro/receber/${parcelaId}/quitar`, { method: "POST", body: dados }),

    /** Cobrança amigável no WhatsApp (`receivable.overdue`), ignorando o dedupe: alguém pediu. */
    cobrar: (parcelaId: string) => request<ParcelaItem>(`/financeiro/receber/${parcelaId}/cobrar`, { method: "POST" }),

    /** Cancela a parcela com motivo (acordo refeito, erro de lançamento) — G/O/F. */
    cancelarParcela: (parcelaId: string, motivo: string, rowVersion?: number | null) =>
        request<ParcelaItem>(`/financeiro/receber/${parcelaId}/cancelar`, { method: "POST", body: { motivo, rowVersion } }),

    comissoes: (periodo?: string | null, usuarioId?: string | null) => request<ComissoesResposta>("/financeiro/comissoes", { query: { periodo, usuarioId } }),

    /** Fecha o período: só avança (Pendente → Aprovada → Paga). G/O/F. */
    fecharComissoes: (periodo: string, status: CommissionStatus, usuarioId?: string | null) =>
        request<FechamentoResposta>("/financeiro/comissoes/fechar", {
            method: "POST",
            body: { periodo, status, usuarioId },
        }),

    /** URL do recibo em HTML — abre em nova aba e o navegador imprime (ou salva em PDF). */
    reciboUrl: (pagamentoId: string) => `/api/financeiro/recibo/${pagamentoId}`,
};

/** Chaves do TanStack Query do módulo (CONTEXTO §5.2): sempre ["financeiro", tenantId, ...]. */
export const financeiroKeys = {
    todas: (tenantId: string | null | undefined) => ["financeiro", tenantId ?? null] as const,
    resumo: (tenantId: string | null | undefined, data: string | null) => ["financeiro", tenantId ?? null, "resumo", data] as const,
    os: (tenantId: string | null | undefined, osId: string) => ["financeiro", tenantId ?? null, "os", osId] as const,
    receber: (tenantId: string | null | undefined, filtro: ReceberFiltro) => ["financeiro", tenantId ?? null, "receber", filtro] as const,
    cobranca: (tenantId: string | null | undefined, cobrancaId: string) => ["financeiro", tenantId ?? null, "cobranca", cobrancaId] as const,
    comissoes: (tenantId: string | null | undefined, periodo: string | null, usuarioId: string | null) =>
        ["financeiro", tenantId ?? null, "comissoes", periodo, usuarioId] as const,
};
