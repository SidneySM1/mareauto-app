// Início e Relatórios (API.md §20): `GET /api/inicio` e `GET /api/relatorios/*`.
// Toda chamada HTTP do módulo mora aqui; páginas e componentes só usam `relatoriosApi`.
// O integrador registra em `lib/api/index.ts` como `relatorios`.
//
// Contrato VINCULANTE: nomes de rota e de campo vêm de API.md §20 — o backend é escrito contra o
// mesmo documento. ACRÉSCIMOS deste módulo, todos documentados no relatório do agente:
//   · `GET /api/relatorios/disponiveis` — quais cartões ESTE usuário pode abrir (REQUISITOS §3 dá
//     `relatorios.gerencial` ao Comercial só para o Radar e ao Financeiro só para dinheiro; sem
//     isto a tela mostraria nove cartões e levaria 403 em oito);
//   · `avisos[]` na resposta do Início — bloco que não pôde ser calculado, com o motivo em
//     português. É o que deixa a tela mostrar um cartão explicando em vez de sumir ou cair;
//   · `radar.disponivel` — falso quando o módulo não respondeu. Diferente de "0 sugestões";
//   · `kpis.faturamentoDia` e `aReceber` podem ser `null` (módulo financeiro desligado): null é
//     "não sei", 0 é "não entrou nada", e a tela escreve coisas diferentes;
//   · `etapas[]` no funil do Radar — a ordem e os rótulos do gráfico vêm prontos do servidor.
import { request, requestBlob } from "./client";
import type {
    AppointmentStatus,
    NotificationSeverity,
    PaymentMethod,
    ServiceOrderOrigin,
    ServiceOrderStatus,
    UserRole,
} from "./types";

// ── Início (GET /api/inicio) ───────────────────────────────────────────────

export interface ContagemPorStatus {
    status: ServiceOrderStatus;
    rotulo: string;
    quantidade: number;
}

export interface ContagemPorOrigem {
    origem: ServiceOrderOrigin;
    rotulo: string;
    quantidade: number;
}

export interface KpisDoInicio {
    /** "oficina" (painel) ou "proprio" (mecânico: só as OS dele). */
    escopo: "oficina" | "proprio";
    patioPorStatus: ContagemPorStatus[];
    noPatio: number;
    aguardandoCliente: number;
    prontos: number;
    atrasadas: number;
    aguardandoPecas: number;
    /** `null` = módulo financeiro desligado ou papel sem acesso. NUNCA tratar como zero. */
    faturamentoDia: number | null;
    aReceber: number | null;
}

export interface ItemDeAtencao {
    /** Chave estável em inglês (`overdue`, `quotes_waiting`…) — escolhe o ícone. */
    tipo: string;
    tipoRotulo: string;
    /** Frase pronta ("3 OS com prazo vencido"). */
    rotulo: string;
    quantidade: number;
    link: string;
    severidade: NotificationSeverity;
    severidadeRotulo: string;
}

export interface AgendaDeHojeItem {
    id: string;
    hora: string;
    cliente: string;
    veiculo: string | null;
    placa: string | null;
    motivo: string;
    status: AppointmentStatus;
    statusRotulo: string;
    osId: string | null;
}

export interface RadarNoInicio {
    /** Falso = "ligue o Radar para ver"; os contadores não valem. */
    disponivel: boolean;
    motivo: string | null;
    novasHoje: number;
    matchesHoje: number;
    naFila: number;
}

export interface IntegracaoComErro {
    provider: string;
    nome: string;
    detalhe: string | null;
    desdeQuando: string | null;
}

export interface ItemDeBoasVindas {
    chave: string;
    rotulo: string;
    feito: boolean;
    link: string;
}

export interface BoasVindas {
    itens: ItemDeBoasVindas[];
    feitos: number;
    total: number;
}

export interface CardDoMeuDia {
    id: string;
    numero: number;
    status: ServiceOrderStatus;
    statusRotulo: string;
    placa: string | null;
    veiculo: string | null;
    cliente: string;
    queixa: string;
    prazo: string | null;
    atrasada: boolean;
    clienteAguardando: boolean;
    pedidosDePecaAbertos: number;
}

export interface OsEmContato {
    id: string;
    numero: number;
    cliente: string;
    veiculo: string | null;
    placa: string | null;
    criadaEm: string;
    tentativas: number;
    origem: ServiceOrderOrigin;
    origemRotulo: string;
}

export interface EtapaDoFunil {
    chave: string;
    rotulo: string;
    quantidade: number;
}

export interface MatchesPorUsuario {
    usuarioId: string;
    nome: string;
    matches: number;
    entregues: number;
    receita: number;
}

export interface FunilDoRadar {
    disponivel: boolean;
    geradas: number;
    exibidas: number;
    matches: number;
    respondidas: number;
    agendadas: number;
    entregues: number;
    receita: number;
    taxaDeMatch: number;
    taxaDeConversao: number;
    etapas: EtapaDoFunil[];
    porUsuario: MatchesPorUsuario[];
}

/** Bloco que o servidor não conseguiu calcular; a tela mostra o cartão com o motivo. */
export interface AvisoDeBloco {
    bloco: string;
    motivo: string;
}

export interface Inicio {
    papel: UserRole;
    papelRotulo: string;
    /** "Bom dia" / "Boa tarde" / "Boa noite" no fuso da oficina. */
    saudacao: string;
    hoje: string;
    kpis: KpisDoInicio | null;
    atencao: ItemDeAtencao[];
    /** `null` = este papel não vê agenda (Financeiro, Estoquista). */
    agendaHoje: AgendaDeHojeItem[] | null;
    totalDaAgendaHoje: number;
    radar: RadarNoInicio | null;
    integracoesComErro: IntegracaoComErro[] | null;
    firstRun: BoasVindas | null;
    meuDia: CardDoMeuDia[] | null;
    funilRadar: FunilDoRadar | null;
    osEmContato: OsEmContato[] | null;
    avisos: AvisoDeBloco[];
}

// ── Relatórios (GET /api/relatorios/*) ─────────────────────────────────────

export type AgrupamentoDeRelatorio = "dia" | "semana" | "mes";

export interface FiltroDeRelatorio {
    de?: string;
    ate?: string;
    agrupar?: AgrupamentoDeRelatorio;
}

export interface RelatoriosDisponiveis {
    relatorios: { chave: string; nome: string }[];
    modulos: { financeiro: boolean; estoque: boolean; radar: boolean; pesquisa: boolean };
}

export interface PontoDeFaturamento {
    chave: string;
    rotulo: string;
    maoDeObra: number;
    pecas: number;
    terceiros: number;
    taxas: number;
    descontos: number;
    total: number;
    osEntregues: number;
}

export interface RelatorioDeFaturamento {
    periodo: string;
    baldes: PontoDeFaturamento[];
    totais: PontoDeFaturamento;
    ticketMedio: number;
}

export interface TempoPorEtapa {
    status: ServiceOrderStatus;
    rotulo: string;
    horasMedias: number;
    amostras: number;
}

export interface AprovacaoDeOrcamento {
    enviados: number;
    aprovados: number;
    parcialmenteAprovados: number;
    recusados: number;
    expirados: number;
    taxaPorOrcamento: number;
    itensEnviados: number;
    itensAprovados: number;
    itensRecusados: number;
    taxaPorItem: number;
}

export interface RelatorioDeOs {
    periodo: string;
    porStatus: ContagemPorStatus[];
    porOrigem: ContagemPorOrigem[];
    criadas: number;
    entregues: number;
    canceladas: number;
    tempoPorEtapa: TempoPorEtapa[];
    horasDePortaAPorta: number | null;
    aprovacao: AprovacaoDeOrcamento;
}

export interface ProdutividadeDeMecanico {
    usuarioId: string;
    nome: string;
    horasApontadas: number;
    horasVendidas: number;
    osConcluidas: number;
    horasDeRetrabalho: number;
    retornosEmGarantia: number;
    ticketMedio: number;
    faturamento: number;
    /** `null` = sem avaliação no período. A tela mostra "—", nunca 0. */
    nps: number | null;
    avaliacoes: number;
    eficiencia: number;
}

export interface RelatorioDeMecanicos {
    periodo: string;
    itens: ProdutividadeDeMecanico[];
}

export interface RelatorioDeClientes {
    periodo: string;
    ticketMedio: number;
    clientesAtendidos: number;
    novos: number;
    recorrentes: number;
    recorrenciaMedia12m: number;
    semRetorno6Meses: number;
    ativos: number;
}

export interface ItemDeCatalogo {
    id: string | null;
    descricao: string;
    vezes: number;
    total: number;
}

export interface RelatorioDeCatalogo {
    periodo: string;
    topServicos: ItemDeCatalogo[];
    topPecas: ItemDeCatalogo[];
    maisRecusados: ItemDeCatalogo[];
}

export interface RelatorioDoRadar {
    periodo: string;
    funil: FunilDoRadar;
}

export interface RecebimentoPorForma {
    forma: PaymentMethod;
    rotulo: string;
    quantidade: number;
    total: number;
    liquido: number;
}

export interface RelatorioFinanceiro {
    periodo: string;
    porForma: RecebimentoPorForma[];
    recebido: number;
    estornado: number;
    aReceber: number;
    vencido: number;
    parcelasVencidas: number;
    comissoesPendentes: number;
    comissoesPagas: number;
}

export interface PecaNoEstoque {
    id: string;
    sku: string;
    nome: string;
    saldo: number;
    reservado: number;
    minimo: number | null;
    custoMedio: number | null;
    valorEmEstoque: number;
    ultimaSaida: string | null;
    /** `null` = sem o módulo de estoque não há como saber. */
    diasParado: number | null;
    giroNoPeriodo: number;
}

export interface RelatorioDeEstoque {
    periodo: string;
    /** Falso = módulo `estoque` desligado: "parado" e "giro" não valem. */
    movimentosDisponiveis: boolean;
    abaixoDoMinimo: PecaNoEstoque[];
    parados: PecaNoEstoque[];
    valorTotalEmEstoque: number;
    totalDePecas: number;
}

export interface ResumoEnviado {
    id: string;
    chave: string;
    rotulo: string;
    dia: string;
    enviadoEm: string;
    destino: string;
    /** Mapa `resumo.*` → texto já formatado pelo servidor. */
    resumo: Record<string, string>;
}

export interface EnvioDeResumo {
    enviado: boolean;
    mensagem: string;
    dia: string;
}

// ── Cliente ────────────────────────────────────────────────────────────────

/** Chaves do TanStack Query: sempre `["relatorios", tenantId, ...]` (CONTEXTO §5.2). */
export const relatoriosKeys = {
    raiz: (tenantId?: string | null) => ["relatorios", tenantId ?? null] as const,
    inicio: (tenantId?: string | null) => ["relatorios", tenantId ?? null, "inicio"] as const,
    disponiveis: (tenantId?: string | null) => ["relatorios", tenantId ?? null, "disponiveis"] as const,
    cartao: (tenantId: string | null | undefined, chave: string, filtro: FiltroDeRelatorio) =>
        ["relatorios", tenantId ?? null, chave, filtro.de ?? null, filtro.ate ?? null, filtro.agrupar ?? "dia"] as const,
    resumos: (tenantId?: string | null) => ["relatorios", tenantId ?? null, "resumos"] as const,
};

const query = (filtro: FiltroDeRelatorio) => ({ de: filtro.de, ate: filtro.ate, agrupar: filtro.agrupar });

export const relatoriosApi = {
    /** `GET /api/inicio` — o painel por papel (TELAS §3.2). */
    inicio: () => request<Inicio>("/inicio"),

    disponiveis: () => request<RelatoriosDisponiveis>("/relatorios/disponiveis"),

    faturamento: (filtro: FiltroDeRelatorio = {}) =>
        request<RelatorioDeFaturamento>("/relatorios/faturamento", { query: query(filtro) }),

    os: (filtro: FiltroDeRelatorio = {}) => request<RelatorioDeOs>("/relatorios/os", { query: query(filtro) }),

    mecanicos: (filtro: FiltroDeRelatorio = {}) =>
        request<RelatorioDeMecanicos>("/relatorios/mecanicos", { query: query(filtro) }),

    clientes: (filtro: FiltroDeRelatorio = {}) =>
        request<RelatorioDeClientes>("/relatorios/clientes", { query: query(filtro) }),

    catalogo: (filtro: FiltroDeRelatorio = {}) =>
        request<RelatorioDeCatalogo>("/relatorios/catalogo", { query: query(filtro) }),

    radar: (filtro: FiltroDeRelatorio = {}) => request<RelatorioDoRadar>("/relatorios/radar", { query: query(filtro) }),

    financeiro: (filtro: FiltroDeRelatorio = {}) =>
        request<RelatorioFinanceiro>("/relatorios/financeiro", { query: query(filtro) }),

    estoque: (filtro: FiltroDeRelatorio = {}) =>
        request<RelatorioDeEstoque>("/relatorios/estoque", { query: query(filtro) }),

    resumos: (limite?: number) => request<{ itens: ResumoEnviado[] }>("/relatorios/resumos", { query: { limite } }),

    /** Manda o resumo agora (API §20). `tipo` padrão é o diário. */
    enviarResumoAgora: (tipo: "diario" | "semanal" = "diario") =>
        request<EnvioDeResumo>("/relatorios/resumos/enviar-agora", { method: "POST", body: { tipo } }),

    /** Baixa o CSV de um cartão com os MESMOS filtros da tela (API §20). */
    csv: (chave: string, filtro: FiltroDeRelatorio = {}) =>
        requestBlob(`/relatorios/${chave}/csv`, query(filtro)),
};
