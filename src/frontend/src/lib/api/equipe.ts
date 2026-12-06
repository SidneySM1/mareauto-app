// Equipe e perfil (API.md §2): lista de membros, convite por e-mail com papel, reenvio/cancelamento do
// convite, troca de papel, ativar/desativar e o perfil do próprio usuário (dados, foto, tema, senha).
// Registrado em `src/lib/api/index.ts` pelo INTEGRADOR como `equipe: equipeApi`.
import type { PageParams, Paged } from "./client";
import { request } from "./client";
import type { UserRole } from "./types";

/** Estado derivado do membro (senha + convite + ativo); rótulos em `src/lib/labels/equipe.ts`. */
export const MEMBRO_STATUSES = ["Ativo", "Inativo", "ConvitePendente", "ConviteVencido"] as const;
export type MembroStatus = (typeof MEMBRO_STATUSES)[number];

export const TEMAS = ["light", "dark", "system"] as const;
export type TemaPreferido = (typeof TEMAS)[number];

export const DENSIDADES = ["confortavel", "compacta"] as const;
export type Densidade = (typeof DENSIDADES)[number];

export interface Membro {
    id: string;
    nome: string;
    email: string;
    papel: UserRole;
    papelRotulo: string;
    status: MembroStatus;
    statusRotulo: string;
    ativo: boolean;
    /** E.164 sem "+" (ex.: "5585999990000"). */
    telefone: string | null;
    telefoneFormatado: string | null;
    avatarUrl: string | null;
    /** Cor na agenda (`#RRGGBB`). */
    cor: string | null;
    especialidades: string[];
    comissaoPercentual: number | null;
    notificarPorWhatsApp: boolean;
    filialId: string | null;
    filial: string | null;
    /** Último login (ISO UTC); null para quem nunca entrou. */
    ultimoAcesso: string | null;
    /** Só em convite pendente/vencido. */
    conviteExpiraEm: string | null;
    criadoEm: string;
}

export interface ListarEquipeParams extends PageParams {
    papel?: UserRole;
    ativo?: boolean;
    status?: MembroStatus;
}

export interface ConvidarBody {
    nome: string;
    email: string;
    telefone?: string | null;
    papel: UserRole;
}

/** O link volta na resposta: sem SMTP configurado a tela mostra para copiar/enviar no WhatsApp (EQP-02). */
export interface ConviteCriado {
    usuarioId: string;
    conviteUrl: string;
    expiraEm: string;
    membro: Membro;
}

export interface AtualizarMembroBody {
    nome?: string;
    papel?: UserRole;
    telefone?: string | null;
    especialidades?: string[];
    comissaoPercentual?: number | null;
    cor?: string | null;
    filialId?: string | null;
    notificarPorWhatsApp?: boolean;
}

export interface MembroAtualizado {
    membro: Membro;
    /** true quando o papel mudou: vale no próximo acesso (o claim `role` do token dura 8 h). */
    papelVigenteNoProximoAcesso: boolean;
}

export interface Preferencias {
    tema: TemaPreferido | null;
    densidade: Densidade | null;
}

export interface Perfil {
    id: string;
    nome: string;
    email: string;
    papel: UserRole;
    papelRotulo: string;
    telefone: string | null;
    telefoneFormatado: string | null;
    avatarUrl: string | null;
    cor: string | null;
    especialidades: string[];
    notificarPorWhatsApp: boolean;
    preferencias: Preferencias;
    filialId: string | null;
    filial: string | null;
    ultimoAcesso: string | null;
}

export interface AtualizarPerfilBody {
    nome?: string;
    telefone?: string | null;
    avatarUrl?: string | null;
    notificarPorWhatsApp?: boolean;
    preferencias?: Partial<Preferencias>;
}

export interface ReatribuirOsResultado {
    reatribuidas: number;
}

export const equipeApi = {
    /** `equipe.ver`. Filtros `q` (nome/e-mail), `papel`, `ativo`, `status`. */
    listar: (params: ListarEquipeParams = {}) => request<Paged<Membro>>("/equipe", { query: { ...params } }),

    /** `equipe.ver` ou o próprio usuário. */
    detalhe: (id: string) => request<Membro>(`/equipe/${id}`),

    /** `equipe.convidar`. 400 `papel_nao_permitido` (Gerente não cria Owner) · 409 `email_ja_cadastrado`. */
    convidar: (body: ConvidarBody) => request<ConviteCriado>("/equipe/convites", { method: "POST", body }),

    /** Novo token de 7 dias. 400 `operacao_invalida` se a pessoa já aceitou. */
    reenviarConvite: (id: string) => request<ConviteCriado>(`/equipe/${id}/reenviar-convite`, { method: "POST" }),

    /** Apaga o convite pendente (quem nunca entrou não tem histórico a preservar). */
    cancelarConvite: (id: string) => request<void>(`/equipe/${id}/convite`, { method: "DELETE" }),

    /** `equipe.editar`. 400 `papel_nao_permitido` · 400 `ultimo_owner` · 400 `operacao_invalida` (a si mesmo). */
    atualizar: (id: string, body: AtualizarMembroBody) => request<MembroAtualizado>(`/equipe/${id}`, { method: "PUT", body }),

    /** `equipe.editar`. Desativar preserva o histórico e derruba as sessões vivas. */
    mudarAtivo: (id: string, ativo: boolean) => request<Membro>(`/equipe/${id}/ativo`, { method: "PATCH", body: { ativo } }),

    /** Próprio usuário. */
    perfil: () => request<Perfil>("/equipe/perfil"),

    salvarPerfil: (body: AtualizarPerfilBody) => request<Perfil>("/equipe/perfil", { method: "PUT", body }),

    /** 400 `validacao` com `fields.senhaAtual` quando a senha atual está errada. Derruba as outras sessões. */
    trocarSenha: (body: { senhaAtual: string; novaSenha: string }) => request<void>("/equipe/perfil/senha", { method: "PUT", body }),

    /**
     * Reatribuição em lote (EQP-04, P1): a rota é `/api/equipe/{id}/reatribuir-os` (API §2), mas quem a
     * IMPLEMENTA é o módulo `execucao` (mexe em `ServiceOrder`) — até ele entrar, responde 404 e o
     * `ReassignModal` mostra "entra com o módulo Pátio".
     */
    reatribuirOs: (deUsuarioId: string, body: { paraUsuarioId: string; data?: string }) =>
        request<ReatribuirOsResultado>(`/equipe/${deUsuarioId}/reatribuir-os`, { method: "POST", body }),
};

/** Chaves do TanStack Query: `["equipe", tenantId, ...]` (PLANO §5). */
export const equipeKeys = {
    lista: (tenantId: string | null | undefined, params?: ListarEquipeParams) => ["equipe", tenantId ?? null, "lista", params ?? {}] as const,
    membro: (tenantId: string | null | undefined, id: string) => ["equipe", tenantId ?? null, "membro", id] as const,
    perfil: (tenantId: string | null | undefined, userId: string | null | undefined) => ["equipe", tenantId ?? null, "perfil", userId ?? null] as const,
};
