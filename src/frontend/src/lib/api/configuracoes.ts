// Chamadas de /api/configuracoes (API.md §3) — a tela de Configurações (TELAS §3.29).
// Só este arquivo fala HTTP pelo módulo.
//
// A LEITURA É COMPARTILHADA COM A FUNDAÇÃO: `api.auth.configuracoes()` já busca `GET
// /api/configuracoes` para o `useSettings`, com a chave ["configuracoes", tenantId]. Esta tela usa a
// MESMA chave (`configuracoesKeys.tudo`, igual ao `settingsQueryKey`) e o `obter()` daqui, que tipa
// os campos extras (`disponibilidade`, `permissoes`, `variaveisDoTermo`). Uma requisição só, e
// invalidar ["configuracoes", tenantId] depois de salvar atualiza menus e campos de todo o app.
//
// A aba Manutenção NÃO tem rota aqui: os intervalos são do módulo `manutencao`
// (`/api/manutencao/tipos`, API §11), e a tela renderiza o painel que aquele módulo exporta.
import { type QueryValue, request } from "./client";
import type { BayType, ChecklistKind, ConfiguracoesResponse, ModulosFlags, TenantParametros } from "./types";

// ── Leitura ────────────────────────────────────────────────────────────────

/** Abas que dependem de módulo vizinho: `false` = a aba abre desabilitada, com explicação. */
export interface ConfiguracoesDisponibilidade {
    baias: boolean;
    checklists: boolean;
    manutencao: boolean;
}

/** O que ESTE usuário pode fazer na tela (REQUISITOS §3): módulos é só do Dono. */
export interface ConfiguracoesPermissoes {
    editar: boolean;
    modulos: boolean;
}

/** `GET /api/configuracoes` com os campos extras que a tela de Configurações usa. */
export interface ConfiguracoesCompletas extends ConfiguracoesResponse {
    disponibilidade: ConfiguracoesDisponibilidade;
    permissoes: ConfiguracoesPermissoes;
    /** `{{oficina.nome}}`, `{{veiculo.placa}}`… — as variáveis aceitas nos termos. */
    variaveisDoTermo: string[];
}

// ── Escrita ────────────────────────────────────────────────────────────────

/**
 * Em TODOS os corpos abaixo, campo ausente significa **não mexer** — a tela tem oito abas e várias
 * gravam o mesmo registro; cada uma manda só o que mostra. Para apagar texto, mande `""`.
 */
export interface OficinaBody {
    nome?: string;
    nomeFantasia?: string;
    cnpj?: string;
    telefone?: string;
    email?: string;
    logoUrl?: string;
    timezone?: string;
    logradouro?: string;
    numero?: string;
    complemento?: string;
    bairro?: string;
    cidade?: string;
    uf?: string;
    cep?: string;
}

/** As seis flags de REQUISITOS §1. Só Dono (`configuracoes.modulos`). */
export type ModulosBody = Partial<ModulosFlags>;

/** Parâmetros de DOMINIO §2.2. `quoteReminderHours: 0` desliga o lembrete. */
export type ParametrosBody = Partial<TenantParametros>;

export interface TermosBody {
    termoCheckIn?: string;
    termoEntrega?: string;
    /** Repõe os dois textos semeados; ignora `termo*`. */
    restaurarPadrao?: boolean;
}

export interface ChipsBody {
    /** Lista FINAL de chips (≤ 20). */
    chips?: string[];
    restaurarPadrao?: boolean;
}

/** Resposta de toda gravação: o estado novo inteiro + avisos não bloqueantes. */
export interface SalvoResposta {
    configuracoes: ConfiguracoesCompletas;
    avisos: string[];
}

// ── Baias e horários (entidades do módulo agenda) ──────────────────────────

export interface BaiaConfig {
    id: string;
    nome: string;
    tipo: BayType;
    tipoRotulo: string;
    ativa: boolean;
    ordem: number;
}

export interface BaiaBody {
    nome?: string;
    tipo?: BayType;
    ativa?: boolean;
    ordem?: number;
}

export interface BaiaSalva {
    baia: BaiaConfig | null;
    /** `true` quando a baia foi excluída de fato (nunca usada); `false` quando só foi desativada. */
    removida: boolean;
    avisos: string[];
}

export interface HorarioConfig {
    /** 0 = domingo … 6 = sábado. */
    diaSemana: number;
    diaRotulo: string;
    fechado: boolean;
    /** "HH:mm"; `null` quando fechado. */
    abre: string | null;
    fecha: string | null;
    almocoInicio: string | null;
    almocoFim: string | null;
    minutosAbertos: number;
}

export interface HorarioBody {
    diaSemana: number;
    fechado: boolean;
    abre?: string | null;
    fecha?: string | null;
    almocoInicio?: string | null;
    almocoFim?: string | null;
}

export interface HorariosSalvos {
    horarios: HorarioConfig[];
    avisos: string[];
}

export interface AgendaRestaurada {
    baiasCriadas: number;
    diasCriados: number;
    baias: BaiaConfig[];
    horarios: HorarioConfig[];
}

// ── Checklists (modelos; regras no módulo execucao) ────────────────────────

export interface ChecklistTemplateItemConfig {
    id: string;
    rotulo: string;
    grupo: string | null;
    ordem: number;
    maintenanceTypeId: string | null;
    servicoSugeridoId: string | null;
    /** `FL`, `FR`, `RL`, `RR`, `SPARE`. */
    posicaoPneu: string | null;
}

export interface ChecklistTemplateConfig {
    id: string;
    nome: string;
    tipo: ChecklistKind;
    tipoRotulo: string;
    /** Sugerido por padrão na OS. */
    padrao: boolean;
    /** Entra no gate de "marcar pronto" quando `requireChecklistOnReady` está ligado. */
    exigidoNoPronto: boolean;
    ativo: boolean;
    /** Veio do seed; "Restaurar padrão" o recria se faltar. */
    padraoDoSistema: boolean;
    ordem: number;
    itens: ChecklistTemplateItemConfig[];
}

export interface ChecklistTemplateItemBody {
    /** Sem `id` = item novo. */
    id?: string | null;
    rotulo: string;
    grupo?: string | null;
    ordem?: number;
    maintenanceTypeId?: string | null;
    servicoSugeridoId?: string | null;
    posicaoPneu?: string | null;
}

/**
 * `itens` é a lista **FINAL**: item sem `id` é criado, com `id` é atualizado e o que não vier é
 * removido do modelo. Item já respondido em alguma OS não é apagado — volta em `avisos`.
 */
export interface ChecklistTemplateBody {
    nome: string;
    tipo: ChecklistKind;
    padrao?: boolean;
    exigidoNoPronto?: boolean;
    ativo?: boolean;
    ordem?: number;
    itens: ChecklistTemplateItemBody[];
}

export interface ChecklistTemplateSalvo {
    template: ChecklistTemplateConfig | null;
    /** Itens já respondidos em OS que saíram do modelo — a tela MOSTRA isto. */
    avisos: string[];
}

export interface ChecklistsRestaurados {
    itensCriados: number;
    modelos: ChecklistTemplateConfig[];
}

/** `POST /api/arquivos` (API §23) — upload do logo da oficina. */
export interface LogoEnviado {
    id: string;
    url: string;
    contentType: string;
    sizeBytes: number;
}

// ── API ────────────────────────────────────────────────────────────────────

const base = "/configuracoes";
const q = (params: Record<string, QueryValue>) => ({ query: params });

export const configuracoesApi = {
    /** Leitura liberada a qualquer autenticado (alimenta o `useSettings` da fundação). */
    obter: () => request<ConfiguracoesCompletas>(base),

    /** `configuracoes.editar`. */
    salvarOficina: (body: OficinaBody) => request<SalvoResposta>(`${base}/oficina`, { method: "PUT", body }),

    /** `configuracoes.modulos` — **só Dono**. 409 `estoque_com_reservas` traz `itens` no corpo. */
    salvarModulos: (body: ModulosBody) => request<SalvoResposta>(`${base}/modulos`, { method: "PUT", body }),

    /** `configuracoes.editar`. 400 `validacao` traz `fields` com a faixa de cada campo. */
    salvarParametros: (body: ParametrosBody) => request<SalvoResposta>(`${base}/parametros`, { method: "PUT", body }),

    salvarTermos: (body: TermosBody) => request<SalvoResposta>(`${base}/termos`, { method: "PUT", body }),

    salvarChips: (body: ChipsBody) => request<SalvoResposta>(`${base}/chips-queixa`, { method: "PUT", body }),

    /**
     * Logo da oficina: sobe o arquivo e devolve a `url` para pôr em `salvarOficina({ logoUrl })`.
     * O campo do multipart é `file` e o `escopo` separa a pasta no armazenamento.
     */
    enviarLogo: (arquivo: File | Blob, nome?: string) => {
        const form = new FormData();
        form.append("file", arquivo, nome ?? (arquivo instanceof File ? arquivo.name : "logo"));
        form.append("escopo", "logo");
        return request<LogoEnviado>("/arquivos", { method: "POST", body: form });
    },

    baias: {
        /** Liberado a qualquer autenticado (a OS também escolhe baia). */
        listar: (ativas?: boolean) => request<BaiaConfig[]>(`${base}/baias`, q({ ativas })),
        criar: (body: BaiaBody) => request<BaiaSalva>(`${base}/baias`, { method: "POST", body }),
        atualizar: (id: string, body: BaiaBody) => request<BaiaSalva>(`${base}/baias/${id}`, { method: "PUT", body }),
        /** Baia com histórico é DESATIVADA (vem `removida: false` e um aviso). */
        remover: (id: string) => request<BaiaSalva>(`${base}/baias/${id}`, { method: "DELETE" }),
        /** Recria as baias e os dias que faltam, a partir do padrão do módulo agenda. */
        restaurarPadrao: () => request<AgendaRestaurada>(`${base}/baias/restaurar-padrao`, { method: "POST" }),
    },

    horarios: {
        listar: () => request<HorarioConfig[]>(`${base}/horarios`),
        /** Manda de 1 a 7 dias; o que não vier fica como está. */
        salvar: (dias: HorarioBody[]) => request<HorariosSalvos>(`${base}/horarios`, { method: "PUT", body: { dias } }),
    },

    checklists: {
        listar: (ativos?: boolean) => request<ChecklistTemplateConfig[]>(`${base}/checklists`, q({ ativos })),
        obter: (id: string) => request<ChecklistTemplateConfig>(`${base}/checklists/${id}`),
        criar: (body: ChecklistTemplateBody) => request<ChecklistTemplateSalvo>(`${base}/checklists`, { method: "POST", body }),
        atualizar: (id: string, body: ChecklistTemplateBody) =>
            request<ChecklistTemplateSalvo>(`${base}/checklists/${id}`, { method: "PUT", body }),
        /** Modelo em uso é ARQUIVADO (`ativo: false`), não excluído. */
        arquivar: (id: string) => request<ChecklistTemplateSalvo>(`${base}/checklists/${id}`, { method: "DELETE" }),
        restaurarPadrao: () => request<ChecklistsRestaurados>(`${base}/checklists/restaurar-padrao`, { method: "POST" }),
    },
};

/**
 * Chaves do TanStack Query. `tudo` é IGUAL ao `settingsQueryKey` da fundação de propósito: a tela e
 * o `useSettings` compartilham a mesma resposta, e invalidar `todas` atualiza os dois.
 */
export const configuracoesKeys = {
    todas: (tenantId: string | null | undefined) => ["configuracoes", tenantId ?? null] as const,
    tudo: (tenantId: string | null | undefined) => ["configuracoes", tenantId ?? null] as const,
    baias: (tenantId: string | null | undefined) => ["configuracoes", tenantId ?? null, "baias"] as const,
    horarios: (tenantId: string | null | undefined) => ["configuracoes", tenantId ?? null, "horarios"] as const,
    checklists: (tenantId: string | null | undefined) => ["configuracoes", tenantId ?? null, "checklists"] as const,
};
