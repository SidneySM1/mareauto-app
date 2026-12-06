// Agenda (API.md §10): semana/dia por baia ou mecânico, slots livres, agendar (T02/T04), remarcar,
// confirmar, "Chegou" (T07), não compareceu e cancelar (T08), mais os bloqueios com RRULE simples.
// Chaves de cache: ["agenda", tenantId, ...].
import type { AppointmentSource, AppointmentStatus, CustomerType, PlateFormat, ServiceOrderStatus, UserRole } from "@/lib/api/types";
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

    cancelar: (id: string, motivo?: string) =>
        request<AcaoDaAgenda>(`/agenda/${id}/cancelar`, { method: "POST", body: { motivo } }),

    bloqueios: {
        listar: (params?: { de?: string; ate?: string }) =>
            request<BloqueioDaAgenda[]>("/agenda/bloqueios", { query: { ...params } }),
        criar: (body: BloqueioBody) => request<BloqueioDaAgenda>("/agenda/bloqueios", { method: "POST", body }),
        atualizar: (id: string, body: BloqueioBody) =>
            request<BloqueioDaAgenda>(`/agenda/bloqueios/${id}`, { method: "PUT", body }),
        apagar: (id: string) => request<void>(`/agenda/bloqueios/${id}`, { method: "DELETE" }),
    },
};

/** Chaves de cache do módulo (CONTEXTO §5.2): `["agenda", tenantId, ...]`. */
export const agendaKeys = {
    todos: (tenantId: string | null | undefined) => ["agenda", tenantId ?? null] as const,
    periodo: (tenantId: string | null | undefined, params?: unknown) =>
        ["agenda", tenantId ?? null, "periodo", params ?? null] as const,
    opcoes: (tenantId: string | null | undefined) => ["agenda", tenantId ?? null, "opcoes"] as const,
    agendamento: (tenantId: string | null | undefined, id: string) => ["agenda", tenantId ?? null, "agendamento", id] as const,
    disponibilidade: (tenantId: string | null | undefined, params?: unknown) =>
        ["agenda", tenantId ?? null, "disponibilidade", params ?? null] as const,
    bloqueios: (tenantId: string | null | undefined, params?: unknown) =>
        ["agenda", tenantId ?? null, "bloqueios", params ?? null] as const,
};

/** Papéis que podem ser reservados numa agenda (para o Select de mecânico). */
export const AGENDA_MECHANIC_ROLES: UserRole[] = ["Mechanic", "MechanicAssistant"];
