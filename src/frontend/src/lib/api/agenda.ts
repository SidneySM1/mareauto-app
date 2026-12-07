// Agenda (API.md §10): semana/dia por baia ou mecânico, slots livres, agendar (T02/T04), remarcar,
// confirmar, "Chegou" (T07), não compareceu e cancelar (T08), mais os bloqueios com RRULE simples.
// Chaves de cache: ["agenda", tenantId, ...].
import type { AppointmentSource, AppointmentStatus, CustomerType, PlateFormat, ServiceOrderStatus, UserRole, VehicleCategory } from "@/lib/api/types";
import { request } from "./client";

// ── Objetos do card ───────────────────────────────────────────────────────

export interface ClienteDoAgendamento {
    /** null no agendamento só com nome e telefone (não há cliente cadastrado ainda). */
    id: string | null;
    nome: string;
    /** Só vem completo para quem tem `clientes.telefone_completo`. */
    telefone: string | null;
    telefoneMascarado: string | null;
    temWhatsApp: boolean;
    cadastrado: boolean;
    tipo?: CustomerType;
}

export interface VeiculoDoAgendamento {
    id: string;
    placa: string | null;
    placaFormatada: string | null;
    formatoPlaca: PlateFormat;
    marca: string;
    familia: string;
    anoModelo: number | null;
    /** Rota anônima do backend; funciona em `<img src>`. */
    imagemUrl: string | null;
    logoUrl: string | null;
}

/** Baia, mecânico ou serviço resumidos. `cor` é a cor de calendário do mecânico. */
export interface RecursoResumo {
    id: string;
    nome: string;
    cor: string | null;
    tipo: string | null;
    tipoRotulo: string | null;
}

export interface Agendamento {
    id: string;
    /** `YYYY-MM-DD` no fuso da oficina. */
    data: string;
    /** `HH:MM` no fuso da oficina. */
    inicio: string;
    fim: string;
    minutos: number;
    status: AppointmentStatus;
    statusRotulo: string;
    cliente: ClienteDoAgendamento;
    veiculo: VeiculoDoAgendamento | null;
    servicos: RecursoResumo[];
    mecanico: RecursoResumo | null;
    baia: RecursoResumo | null;
    /** OS vinculada; null no agendamento avulso (decisão 16 do PLANO). */
    osId: string | null;
    osNumero: number | null;
    osStatus: ServiceOrderStatus | null;
    /** true enquanto "Chegou" leva ao wizard ou aplica T07. */
    podeDarEntrada: boolean;
    motivo: string;
    origem: AppointmentSource;
    origemRotulo: string;
    observacao: string | null;
    confirmadoEm: string | null;
    chegouEm: string | null;
    motivoCancelamento: string | null;
    /** Exigido de volta no PUT (API §0); null fora do PostgreSQL. */
    rowVersion: number | null;
    /** Veio do link público (AGE-06). Com `status: "Scheduled"`, é pedido esperando a recepção. */
    pedidoPublico: boolean;
    /** O veículo nas palavras de quem agendou ("Carro · Honda Civic 2008 · ABC-1D23"); null com veículo cadastrado. */
    veiculoInformado: string | null;
    /**
     * NIVEIS §1.4 — peso do nível do cliente que colocou este card na frente dos outros da MESMA
     * faixa de horário. 0 = não disputou faixa, ou o nível não concede prioridade.
     */
    prioridadeNivel: number;
}

export interface HorarioDoDia {
    diaSemana: number;
    diaSemanaRotulo: string;
    abre: string | null;
    fecha: string | null;
    almocoInicio: string | null;
    almocoFim: string | null;
    fechado: boolean;
}

export interface BloqueioDaAgenda {
    id: string;
    data: string;
    inicio: string;
    fim: string;
    motivo: string;
    baiaId: string | null;
    baiaNome: string | null;
    mecanicoId: string | null;
    mecanicoNome: string | null;
    oficinaToda: boolean;
    recorrente: boolean;
    /** RRULE simples normalizada (ex.: "FREQ=WEEKLY;BYDAY=SA"). */
    rrule: string | null;
}

export interface DiaDaAgenda {
    data: string;
    diaSemana: number;
    horario: HorarioDoDia;
    bloqueios: BloqueioDaAgenda[];
    agendamentos: Agendamento[];
}

export interface AgendaPeriodo {
    de: string;
    ate: string;
    /** Fuso IANA da oficina (as horas da agenda são locais). */
    fuso: string;
    dias: DiaDaAgenda[];
    baias: RecursoResumo[];
    mecanicos: RecursoResumo[];
}

export interface ServicoDaAgenda {
    id: string;
    nome: string;
    minutos: number;
    categoria: string;
}

export interface OpcoesDaAgenda {
    baias: RecursoResumo[];
    mecanicos: RecursoResumo[];
    servicos: ServicoDaAgenda[];
    horarios: HorarioDoDia[];
    /** Linhas da grade (30 min). */
    passoMinutos: number;
    duracaoPadraoMinutos: number;
    podeSobreReservar: boolean;
    podeEditar: boolean;
    podeDarEntrada: boolean;
    /** false = módulo de OS não ligado: só agendamento com nome e telefone. */
    osDisponivel: boolean;
    fuso: string;
}

export interface SlotDaAgenda {
    inicio: string;
    fim: string;
    livre: boolean;
    /** "Ocupado", "Almoço" ou o motivo do bloqueio. */
    motivo: string | null;
}

export interface Disponibilidade {
    data: string;
    minutos: number;
    horario: HorarioDoDia;
    slots: SlotDaAgenda[];
}

export interface AcaoDaAgenda {
    agendamento: Agendamento;
    /** Conflitos de baia/mecânico/bloqueio/horário — o aviso amarelo da tela. */
    avisos: string[];
    osId: string | null;
    osNumero: number | null;
    /** Vem no "Chegou" sem OS: leva ao wizard de Nova entrada já pré-preenchido. */
    wizardUrl: string | null;
}

// ── Corpos ────────────────────────────────────────────────────────────────

export interface NovoAgendamentoBody {
    data: string;
    inicio: string;
    /** 0 ou ausente = soma dos serviços escolhidos, arredondada para 30 min. */
    minutos?: number;
    /** OS em Contato: vincula e aplica T04, sem criar outra OS. */
    osId?: string | null;
    clienteId?: string | null;
    veiculoId?: string | null;
    contatoNome?: string | null;
    contatoTelefone?: string | null;
    servicoIds?: string[];
    baiaId?: string | null;
    mecanicoId?: string | null;
    motivo?: string;
    origem?: AppointmentSource;
    observacao?: string | null;
    enviarConfirmacao?: boolean;
    /** Confirmação explícita de sobre-reserva depois de um 409 `conflito_agenda`. */
    forcar?: boolean;
}

export interface EditarAgendamentoBody {
    data?: string;
    inicio?: string;
    minutos?: number;
    baiaId?: string | null;
    limparBaia?: boolean;
    mecanicoId?: string | null;
    limparMecanico?: boolean;
    servicoIds?: string[];
    motivo?: string;
    observacao?: string | null;
    rowVersion?: number | null;
    forcar?: boolean;
}

export interface BloqueioBody {
    baiaId?: string | null;
    mecanicoId?: string | null;
    /** `YYYY-MM-DDTHH:MM` (hora local da oficina) ou ISO com fuso. */
    inicio: string;
    fim: string;
    motivo: string;
    /** RRULE simples: FREQ, INTERVAL, BYDAY, BYMONTHDAY, COUNT, UNTIL. */
    rrule?: string | null;
}

export interface AgendaParams {
    de?: string;
    ate?: string;
    /** Só documenta a intenção da tela (colunas por baia ou por mecânico). */
    recurso?: "baia" | "mecanico";
    baiaId?: string;
    mecanicoId?: string;
}

// ── Link público de agendamento (AGE-06) ──────────────────────────────────

/** Par `{id, rotulo}` dos Select de tipo de veículo e papel. */
export interface OpcaoRotulada {
    id: string;
    rotulo: string;
}

export interface ServicoDoCatalogoParaLink {
    id: string;
    nome: string;
    categoria: string;
    minutos: number;
}

/** O que a tela usa para EXPLICAR cada escolha (e avisar quando o grupo não está configurado). */
export interface ApoioDoLinkPublico {
    servicos: ServicoDoCatalogoParaLink[];
    tiposDeVeiculo: OpcaoRotulada[];
    /** Só os papéis que têm gente ativa na oficina. */
    papeis: OpcaoRotulada[];
    baiasAtivas: number;
    /** false = Integrações › WhatsApp sem grupo escolhido: "avisar no grupo" não chega a ninguém. */
    grupoConfigurado: boolean;
    /** Unidades ATIVAS quando `filiais` está ligado; > 1 significa que o link serve só a principal. */
    unidadesAtivas: number;
    maximoPorFaixa: number;
}

export interface LinkPublico {
    ligado: boolean;
    /** A URL pronta para colar no Instagram. */
    link: string;
    versaoDoLink: number;
    servicoIds: string[];
    categoriasDeVeiculo: VehicleCategory[];
    antecedenciaMinimaHoras: number;
    janelaMaximaDias: number;
    minutosPorEncaixe: number;
    porFaixaDeHorario: number;
    confirmacaoAutomatica: boolean;
    avisarGrupo: boolean;
    /** E.164 sem "+", ou null. */
    avisarNumero: string | null;
    avisarNumeroFormatado: string | null;
    avisarPapeis: UserRole[];
    exigirPlaca: boolean;
    maximoEmAbertoPorTelefone: number;
    maximoPorIpPorDia: number;
    recado: string | null;
    /** Tem o mínimo para ligar: serviço, tipo de veículo e destino de aviso. */
    podeLigar: boolean;
    apoio: ApoioDoLinkPublico;
}

/** Corpo do `PUT`: campo ausente não muda. */
export interface LinkPublicoBody {
    ligado?: boolean;
    servicoIds?: string[];
    categoriasDeVeiculo?: VehicleCategory[];
    antecedenciaMinimaHoras?: number;
    janelaMaximaDias?: number;
    minutosPorEncaixe?: number;
    porFaixaDeHorario?: number;
    confirmacaoAutomatica?: boolean;
    avisarGrupo?: boolean;
    avisarNumero?: string | null;
    limparAvisarNumero?: boolean;
    avisarPapeis?: UserRole[];
    exigirPlaca?: boolean;
    maximoEmAbertoPorTelefone?: number;
    maximoPorIpPorDia?: number;
    recado?: string | null;
}

// ── Página pública /p/agendar/:token ──

export interface HorarioPublico {
    diaSemana: number;
    diaSemanaRotulo: string;
    abre: string | null;
    fecha: string | null;
    almocoInicio: string | null;
    almocoFim: string | null;
    fechado: boolean;
}

/** A oficina como o cliente a vê. Nada de dado interno. */
export interface OficinaPublica {
    nome: string;
    logoUrl: string | null;
    /** E.164 sem "+", para montar o `wa.me`. */
    telefone: string | null;
    telefoneFormatado: string | null;
    endereco: string;
    /** Fuso IANA da oficina: toda hora desta resposta é hora DELA, não do celular. */
    fuso: string;
    horarios: HorarioPublico[];
}

export interface ServicoPublico {
    id: string;
    nome: string;
    minutos: number;
    categoria: string;
}

/** Um dia com as faixas LIVRES. Sem contagem, sem nome de ninguém. */
export interface DiaPublico {
    data: string;
    diaSemanaRotulo: string;
    fechado: boolean;
    horarios: string[];
}

export interface AgendarPublico {
    oficina: OficinaPublica;
    recado: string | null;
    servicos: ServicoPublico[];
    tiposDeVeiculo: OpcaoRotulada[];
    minutos: number;
    antecedenciaMinimaHoras: number;
    janelaMaximaDias: number;
    exigirPlaca: boolean;
    confirmacaoAutomatica: boolean;
    maximoDeServicos: number;
    dias: DiaPublico[];
}

export interface AgendarPublicoBody {
    servicoIds: string[];
    categoriaDeVeiculo: VehicleCategory | null;
    nome: string;
    telefone: string;
    data: string;
    inicio: string;
    placa?: string | null;
    veiculoDescricao?: string | null;
    observacao?: string | null;
    /** Campo-armadilha: fica invisível na tela e só robô preenche. Mande sempre vazio. */
    site?: string;
}

export interface AgendarPublicoResultado {
    ok: boolean;
    status: AppointmentStatus;
    statusRotulo: string;
    data: string;
    inicio: string;
    /** Código curto para o cliente citar no WhatsApp (não é o id do agendamento). */
    protocolo: string;
    mensagem: string;
    oficina: OficinaPublica;
}

export const agendaApi = {
    /** Dias do período com horário, bloqueios e agendamentos (`agenda.ver`). */
    periodo: (params?: AgendaParams) => request<AgendaPeriodo>("/agenda", { query: { ...params } }),

    /** Baias, mecânicos, serviços com duração e o que este usuário pode fazer. */
    opcoes: () => request<OpcoesDaAgenda>("/agenda/opcoes"),

    /** Um agendamento (o wizard de Nova entrada lê por aqui). */
    obter: (id: string) => request<Agendamento>(`/agenda/${id}`),

    /** Grade de 30 min do dia para o recurso pedido. */
    disponibilidade: (params: { data: string; minutos?: number; baiaId?: string | null; mecanicoId?: string | null }) =>
        request<Disponibilidade>("/agenda/disponibilidade", { query: { ...params } }),

    /**
     * Agenda (`agenda.editar`). Com `osId` aplica T04 na OS em Contato; com cliente+veículo cria a OS
     * `Scheduled` (T02); só com nome e telefone não cria OS. Conflito → 409 `conflito_agenda`
     * (reenvie com `forcar: true`) ou 200 com `avisos` para quem tem `agenda.sobre_reservar`.
     * Veículo com OS aberta → 409 `os_aberta_para_veiculo` com `osId`/`osNumero` no corpo.
     */
    criar: (body: NovoAgendamentoBody) => request<AcaoDaAgenda>("/agenda", { method: "POST", body }),

    /** Remarcar/editar (`appointment.rescheduled_or_cancelled` quando o horário muda). */
    atualizar: (id: string, body: EditarAgendamentoBody) => request<AcaoDaAgenda>(`/agenda/${id}`, { method: "PUT", body }),

    confirmar: (id: string) => request<AcaoDaAgenda>(`/agenda/${id}/confirmar`, { method: "POST" }),

    /** "Chegou" (`os.criar`): devolve `wizardUrl` sem OS ou aplica T07 quando a OS já existe. */
    chegou: (id: string) => request<AcaoDaAgenda>(`/agenda/${id}/chegou`, { method: "POST" }),

    naoCompareceu: (id: string) => request<AcaoDaAgenda>(`/agenda/${id}/nao-compareceu`, { method: "POST" }),

    cancelar: (id: string, motivo?: string) => request<AcaoDaAgenda>(`/agenda/${id}/cancelar`, { method: "POST", body: { motivo } }),

    bloqueios: {
        listar: (params?: { de?: string; ate?: string }) => request<BloqueioDaAgenda[]>("/agenda/bloqueios", { query: { ...params } }),
        criar: (body: BloqueioBody) => request<BloqueioDaAgenda>("/agenda/bloqueios", { method: "POST", body }),
        atualizar: (id: string, body: BloqueioBody) => request<BloqueioDaAgenda>(`/agenda/bloqueios/${id}`, { method: "PUT", body }),
        apagar: (id: string) => request<void>(`/agenda/bloqueios/${id}`, { method: "DELETE" }),
    },

    /** Configuração do link público (AGE-06) — `configuracoes.editar` (Dono e Gerente). */
    linkPublico: {
        obter: () => request<LinkPublico>("/agenda/link-publico"),
        salvar: (body: LinkPublicoBody) => request<LinkPublico>("/agenda/link-publico", { method: "PUT", body }),
        /** Gera outro link; o anterior para de funcionar na hora. */
        novoLink: () => request<LinkPublico>("/agenda/link-publico/novo-link", { method: "POST" }),
    },

    /**
     * Página pública `/p/agendar/:token` — anônima. `servicoIds` entra na consulta porque a duração
     * do encaixe sai da soma dos serviços, e são os encaixes que definem os horários oferecidos.
     * Erros: 404 `link_invalido`, 409 `agendamento_desligado` (com `oficina` no corpo),
     * 409 `horario_ocupado`, 429 `muitos_pedidos`.
     */
    publica: {
        obter: (token: string, servicoIds?: string[]) =>
            request<AgendarPublico>(`/public/agendar/${encodeURIComponent(token)}`, {
                noRefresh: true,
                query: servicoIds?.length ? { servicoIds: servicoIds.join(",") } : undefined,
            }),
        solicitar: (token: string, body: AgendarPublicoBody) =>
            request<AgendarPublicoResultado>(`/public/agendar/${encodeURIComponent(token)}`, {
                method: "POST",
                body,
                noRefresh: true,
            }),
    },
};

/** Chaves de cache do módulo (CONTEXTO §5.2): `["agenda", tenantId, ...]`. */
export const agendaKeys = {
    todos: (tenantId: string | null | undefined) => ["agenda", tenantId ?? null] as const,
    periodo: (tenantId: string | null | undefined, params?: unknown) => ["agenda", tenantId ?? null, "periodo", params ?? null] as const,
    opcoes: (tenantId: string | null | undefined) => ["agenda", tenantId ?? null, "opcoes"] as const,
    agendamento: (tenantId: string | null | undefined, id: string) => ["agenda", tenantId ?? null, "agendamento", id] as const,
    disponibilidade: (tenantId: string | null | undefined, params?: unknown) => ["agenda", tenantId ?? null, "disponibilidade", params ?? null] as const,
    bloqueios: (tenantId: string | null | undefined, params?: unknown) => ["agenda", tenantId ?? null, "bloqueios", params ?? null] as const,
    linkPublico: (tenantId: string | null | undefined) => ["agenda", tenantId ?? null, "link-publico"] as const,
    /** Fora do escopo do tenant de propósito: a página pública não tem sessão. */
    publica: (token: string, servicoIds?: string[]) => ["agenda-publica", token, (servicoIds ?? []).join(",")] as const,
};

/** Papéis que podem ser reservados numa agenda (para o Select de mecânico). */
export const AGENDA_MECHANIC_ROLES: UserRole[] = ["Mechanic", "MechanicAssistant"];
