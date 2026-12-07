// Estoque (API.md §17): saldos, movimentos, inventário, fila de pedidos de peça, compras e
// reposição. Toda chamada HTTP do módulo mora aqui; páginas e componentes só usam `estoqueApi`.
// O integrador registra em `lib/api/index.ts` como `estoque`.
//
// MÓDULO OPCIONAL: com a flag `StockEnabled` desligada toda rota responde
// `403 { code: "modulo_desligado" }`. As telas checam `useModuleEnabled("estoque")` ANTES de
// consultar, então esse 403 só aparece numa corrida (alguém desligou o módulo com a tela aberta).
//
// FORNECEDORES NÃO ESTÃO AQUI, de propósito. A rota `/api/estoque/fornecedores` existe (API §17) e
// apenas delega ao catálogo, mas no front a aba Fornecedores de `/estoque` é um atalho de NAVEGAÇÃO
// para `/catalogo?aba=fornecedores` (TELAS §3.19) e o seletor de fornecedor é o `SupplierComboBox`,
// que já consulta `catalogoApi`. Repetir o cliente aqui daria duas formas de ler a mesma lista.
import { request } from "./client";
import type { PageParams, Paged } from "./client";
import type { PartRequestStatus, PartRequestUrgency, PurchaseOrderStatus, StockMovementType } from "./types";

// ── Tipos de resposta ──────────────────────────────────────────────────────

export interface SaldoItem {
    pecaId: string;
    sku: string;
    nome: string;
    unidade: string;
    /** Saldo físico na prateleira. */
    saldo: number;
    /** Comprometido com OS aberta. */
    reservado: number;
    /** `saldo − reservado`: é o número de decisão de quem compra. */
    disponivel: number;
    minimo: number | null;
    localizacao: string | null;
    /** Custo médio ponderado, mantido pelo estoque. */
    custoMedio: number | null;
    precoVenda: number;
    abaixoDoMinimo: boolean;
    /** Quanto falta para voltar ao mínimo (0 quando está acima). */
    aComprar: number;
    fornecedorPreferidoId: string | null;
    fornecedorPreferido: string | null;
    ativa: boolean;
    /** "20 L", "4 JG" — pronto para exibir. */
    saldoRotulo: string;
}

export interface ResumoDeEstoque {
    pecas: number;
    abaixoDoMinimo: number;
    /** Soma de `saldo × custo médio`: o dinheiro parado na prateleira. */
    valorEmEstoque: number;
    reservado: number;
}

export interface SaldosResposta extends Paged<SaldoItem> {
    /** Calculado sobre TODAS as peças, não sobre a página. */
    resumo: ResumoDeEstoque;
}

export interface MovimentoItem {
    id: string;
    pecaId: string;
    pecaNome: string;
    pecaSku: string;
    unidade: string;
    tipo: StockMovementType;
    tipoRotulo: string;
    /** Com sinal, como foi gravado. */
    quantidade: number;
    quantidadeAbsoluta: number;
    quantidadeRotulo: string;
    custoUnitario: number | null;
    /** `quantidade × custoUnitario`. */
    valor: number | null;
    /** Saldo físico depois deste movimento. */
    saldoDepois: number;
    reservadoDepois: number;
    osId: string | null;
    osNumero: number | null;
    compraId: string | null;
    compraNumero: number | null;
    pedidoPecaId: string | null;
    motivo: string | null;
    atorId: string | null;
    atorNome: string | null;
    criadoEm: string;
}

export interface MovimentoCriado {
    movimento: MovimentoItem;
    saldo: SaldoItem;
    /** O movimento deixou a peça abaixo do mínimo: a tela avisa na hora. */
    abaixoDoMinimo: boolean;
}

export interface InventarioResposta {
    ajustadas: number;
    semDiferenca: number;
    movimentos: MovimentoItem[];
}

export interface PedidoDeEstoqueItem {
    id: string;
    osId: string;
    osNumero: number | null;
    pecaId: string | null;
    pecaSku: string | null;
    descricao: string;
    quantidade: number;
    quantidadeRotulo: string;
    urgencia: PartRequestUrgency;
    urgenciaRotulo: string;
    /** `Blocking`: carro parado. Vai em destaque na fila. */
    bloqueante: boolean;
    status: PartRequestStatus;
    statusRotulo: string;
    previsao: string | null;
    nota: string | null;
    veiculo: string | null;
    placa: string | null;
    cliente: string | null;
    solicitanteId: string | null;
    solicitanteNome: string | null;
    criadoEm: string;
    /** null quando o pedido é texto livre (peça fora do catálogo). */
    saldo: number | null;
    disponivel: number | null;
    reservado: number;
    /** As três flags vêm do servidor: a regra de disponibilidade não é recalculada no front. */
    podeSeparar: boolean;
    podeEntregar: boolean;
    precisaComprar: boolean;
}

export interface PedidoDeEstoqueAcao {
    pedido: PedidoDeEstoqueItem;
    movimento: MovimentoItem | null;
    /** Código da transição aplicada na OS (T25), quando houve. */
    transicao: string | null;
}

export interface ItemDeCompraItem {
    id: string;
    pecaId: string | null;
    pecaSku: string | null;
    descricao: string;
    unidade: string;
    quantidade: number;
    recebida: number;
    pendente: number;
    custoUnitario: number;
    total: number;
    recebido: boolean;
    pedidoPecaId: string | null;
}

export interface CompraItem {
    id: string;
    numero: number;
    fornecedorId: string;
    fornecedor: string;
    status: PurchaseOrderStatus;
    statusRotulo: string;
    previsao: string | null;
    /** "chega em 3 dias", "atrasada há 2 dias". */
    previsaoRotulo: string;
    atrasada: boolean;
    osId: string | null;
    osNumero: number | null;
    total: number;
    observacoes: string | null;
    /** Quanto já chegou, em % da quantidade pedida. */
    recebidoPercent: number;
    enviadaEm: string | null;
    recebidaEm: string | null;
    canceladaEm: string | null;
    motivoCancelamento: string | null;
    podeEditar: boolean;
    podeEnviar: boolean;
    podeReceber: boolean;
    podeCancelar: boolean;
    criadaEm: string;
    itens: ItemDeCompraItem[];
    /** Telefone do fornecedor em E.164 — pedido atrasado rende telefonema, e é a ação da linha. */
    fornecedorTelefone: string | null;
    /** O telefone é celular: o botão de WhatsApp aparece ao lado do de ligar. */
    fornecedorTemWhatsApp: boolean;
}

export interface ResumoDeCompras {
    abertas: number;
    /** Previsão no passado e ainda não recebidas: é a lista que rende telefonema. */
    atrasadas: number;
    totalAberto: number;
}

export interface ComprasResposta extends Paged<CompraItem> {
    resumo: ResumoDeCompras;
}

export interface RecebimentoResposta {
    compra: CompraItem;
    movimentos: MovimentoItem[];
    /** Pedidos de peça do pátio que foram a `Delivered` (T25) com a chegada. */
    pedidosDestravados: number;
    transicoes: string[];
}

export interface ReposicaoItem {
    pecaId: string;
    sku: string;
    nome: string;
    unidade: string;
    saldo: number;
    reservado: number;
    disponivel: number;
    minimo: number | null;
    /** Quanto comprar, já descontado o que vem a caminho. */
    sugerido: number;
    sugeridoRotulo: string;
    pedidosAbertos: number;
    /** Quantidade já pedida a fornecedor e ainda não recebida. */
    emCompra: number;
    temPedidoBloqueante: boolean;
    custoMedio: number | null;
    custoEstimado: number | null;
    fornecedorPreferidoId: string | null;
    fornecedorPreferido: string | null;
}

// ── Filtros e payloads ─────────────────────────────────────────────────────

export interface SaldosFiltro extends PageParams {
    abaixoDoMinimo?: boolean | null;
}

export interface MovimentosFiltro extends PageParams {
    pecaId?: string | null;
    tipo?: StockMovementType | null;
    /** `YYYY-MM-DD` inclusivo. */
    de?: string | null;
    /** `YYYY-MM-DD` inclusivo. */
    ate?: string | null;
    osId?: string | null;
}

export interface MovimentoPayload {
    pecaId: string;
    tipo: StockMovementType;
    /** Sem sinal em Entrada/Baixa/Devolução; COM sinal (delta) no Ajuste. */
    quantidade: number;
    motivo: string;
    /** Só na entrada: é o número que entra no custo médio ponderado. */
    custoUnitario?: number | null;
    osId?: string | null;
}

export interface InventarioPayload {
    contagens: { pecaId: string; contado: number }[];
    motivo?: string | null;
}

export interface PedidosFiltro extends PageParams {
    status?: PartRequestStatus | null;
    osId?: string | null;
}

export interface AcaoNoPedidoPayload {
    nota?: string | null;
    /** `YYYY-MM-DD`. */
    previsao?: string | null;
}

export interface ComprasFiltro extends PageParams {
    status?: PurchaseOrderStatus | null;
    fornecedorId?: string | null;
    osId?: string | null;
}

export interface CompraPayload {
    fornecedorId: string;
    /** `YYYY-MM-DD`. */
    previsao?: string | null;
    osId?: string | null;
    observacoes?: string | null;
    itens: ItemDeCompraPayload[];
}

export interface ItemDeCompraPayload {
    /** Sem peça do catálogo a linha é recebida sem gerar movimento de estoque. */
    pecaId?: string | null;
    descricao?: string | null;
    quantidade: number;
    custoUnitario: number;
    /** Pedido de peça do pátio que esta linha atende (destrava T25 ao receber). */
    partRequestId?: string | null;
}

export interface RecebimentoPayload {
    itens: { itemId: string; quantidadeRecebida: number; custoUnitario?: number | null }[];
    nota?: string | null;
}

// ── Cliente ────────────────────────────────────────────────────────────────

export const estoqueApi = {
    /** Saldos por peça, abaixo do mínimo primeiro (TELAS §3.19). */
    saldos: (filtro: SaldosFiltro = {}) =>
        request<SaldosResposta>("/estoque/saldos", {
            query: {
                abaixoDoMinimo: filtro.abaixoDoMinimo ? true : undefined,
                q: filtro.q,
                page: filtro.page,
                pageSize: filtro.pageSize,
            },
        }),

    movimentos: (filtro: MovimentosFiltro = {}) =>
        request<Paged<MovimentoItem>>("/estoque/movimentos", {
            query: {
                pecaId: filtro.pecaId,
                tipo: filtro.tipo,
                de: filtro.de,
                ate: filtro.ate,
                osId: filtro.osId,
                page: filtro.page,
                pageSize: filtro.pageSize,
            },
        }),

    /** Lançamento manual (Entrada, Baixa, Ajuste, Devolução). Motivo é obrigatório. */
    movimentar: (dados: MovimentoPayload) => request<MovimentoCriado>("/estoque/movimentos", { method: "POST", body: dados }),

    /** Contagem de inventário: só gera ajuste onde há diferença (EST-05). */
    inventariar: (dados: InventarioPayload) => request<InventarioResposta>("/estoque/inventario", { method: "POST", body: dados }),

    /** Sugestão de compra: abaixo do mínimo + pedidos do pátio, menos o que vem a caminho. */
    reposicao: () => request<ReposicaoItem[]>("/estoque/reposicao"),

    // ── Fila de pedidos de peça (EST-04) ──
    //
    // As três ações NÃO escrevem o status do pedido: o servidor chama o módulo `execucao`, que é
    // quem aplica T25 e publica `service_order.parts_received`. A resposta traz `transicao` quando
    // a OS saiu de "aguardando peças" — é o que a tela usa no toast.

    pedidos: (filtro: PedidosFiltro = {}) =>
        request<Paged<PedidoDeEstoqueItem>>("/estoque/pedidos-peca", {
            query: { status: filtro.status, osId: filtro.osId, page: filtro.page, pageSize: filtro.pageSize },
        }),

    separarPedido: (id: string, dados: AcaoNoPedidoPayload = {}) =>
        request<PedidoDeEstoqueAcao>(`/estoque/pedidos-peca/${id}/separar`, { method: "POST", body: dados }),

    entregarPedido: (id: string, dados: AcaoNoPedidoPayload = {}) =>
        request<PedidoDeEstoqueAcao>(`/estoque/pedidos-peca/${id}/entregar`, { method: "POST", body: dados }),

    cancelarPedido: (id: string, dados: AcaoNoPedidoPayload = {}) =>
        request<PedidoDeEstoqueAcao>(`/estoque/pedidos-peca/${id}/cancelar`, { method: "POST", body: dados }),

    // ── Compras (EST-03) ──

    compras: (filtro: ComprasFiltro = {}) =>
        request<ComprasResposta>("/estoque/compras", {
            query: {
                status: filtro.status,
                fornecedorId: filtro.fornecedorId,
                osId: filtro.osId,
                q: filtro.q,
                page: filtro.page,
                pageSize: filtro.pageSize,
            },
        }),

    compra: (id: string) => request<CompraItem>(`/estoque/compras/${id}`),

    criarCompra: (dados: CompraPayload) => request<CompraItem>("/estoque/compras", { method: "POST", body: dados }),

    /** Só no rascunho: pedido já enviado ao fornecedor não muda de item sozinho. */
    atualizarCompra: (id: string, dados: CompraPayload) => request<CompraItem>(`/estoque/compras/${id}`, { method: "PUT", body: dados }),

    enviarCompra: (id: string) => request<CompraItem>(`/estoque/compras/${id}/enviar`, { method: "POST" }),

    cancelarCompra: (id: string, motivo?: string | null) =>
        request<CompraItem>(`/estoque/compras/${id}/cancelar`, { method: "POST", body: { motivo } }),

    /**
     * Conferência de chegada item a item: gera entrada com o custo da NOTA (que recalcula o custo
     * médio), muda o status do pedido e destrava o pedido de peça do pátio (T25).
     */
    receberCompra: (id: string, dados: RecebimentoPayload) =>
        request<RecebimentoResposta>(`/estoque/compras/${id}/receber`, { method: "POST", body: dados }),
};

/** Chaves do TanStack Query do módulo (CONTEXTO §5.2): sempre ["estoque", tenantId, ...]. */
export const estoqueKeys = {
    todas: (tenantId: string | null | undefined) => ["estoque", tenantId ?? null] as const,
    saldos: (tenantId: string | null | undefined, filtro: SaldosFiltro) => ["estoque", tenantId ?? null, "saldos", filtro] as const,
    movimentos: (tenantId: string | null | undefined, filtro: MovimentosFiltro) =>
        ["estoque", tenantId ?? null, "movimentos", filtro] as const,
    pedidos: (tenantId: string | null | undefined, filtro: PedidosFiltro) => ["estoque", tenantId ?? null, "pedidos", filtro] as const,
    reposicao: (tenantId: string | null | undefined) => ["estoque", tenantId ?? null, "reposicao"] as const,
    compras: (tenantId: string | null | undefined, filtro: ComprasFiltro) => ["estoque", tenantId ?? null, "compras", filtro] as const,
    compra: (tenantId: string | null | undefined, id: string) => ["estoque", tenantId ?? null, "compra", id] as const,
};
