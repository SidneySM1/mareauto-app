// Espelho da matriz de permissões de REQUISITOS.md §3 (papel × ação). Serve SÓ para esconder botões,
// menus e rotas; quem decide de verdade é `MareAuto.API.Common.Permissoes` (403 sem_permissao).
//
// Modos por papel (ordem O G R C M A F E = Owner, Manager, Receptionist, Sales, Mechanic,
// MechanicAssistant, Finance, Stock):
//   ✓ = permitido · f = depende de flag em TenantSettings · p = só o próprio (OS atribuída / próprio perfil)
//   L = leitura · - = não
import type { UserRole } from "@/lib/api/types";
import { USER_ROLES } from "@/lib/api/types";

export type PermissionMode = "all" | "flag" | "own" | "read" | "none";

/** Flags de TenantSettings que condicionam permissões (modo `f`). */
export type PermissionFlagName = "MechanicSeesCustomerPhone" | "MechanicCanDeliver" | "MechanicCanSendQuote";
export type PermissionFlags = Record<PermissionFlagName, boolean>;

/** Padrões de DOMINIO §2.2 — valem até GET /api/configuracoes responder. */
export const DEFAULT_PERMISSION_FLAGS: PermissionFlags = {
    MechanicSeesCustomerPhone: true,
    MechanicCanDeliver: false,
    MechanicCanSendQuote: true,
};

type Row = string | { modes: string; flag: PermissionFlagName };

// Uma linha por chave, 8 caracteres na ordem O G R C M A F E.
const MATRIX = {
    "clientes.ver": "✓✓✓✓✓✓✓L",
    "clientes.editar": "✓✓✓✓----",
    "clientes.exportar": "✓✓------",
    "clientes.anonimizar": "✓✓------",
    "clientes.telefone_completo": { modes: "✓✓✓✓ff✓-", flag: "MechanicSeesCustomerPhone" },
    "veiculos.ver": "✓✓✓✓✓✓✓L",
    "veiculos.editar": "✓✓✓✓✓---",
    "veiculos.consultar_placa": "✓✓✓✓✓---",
    "catalogo.ver": "✓✓✓✓✓✓✓✓",
    // Estoquista edita só peças (recorte feito pela tela/backend)
    "catalogo.editar": "✓✓✓----✓",
    "catalogo.ver_custo_peca": "✓✓----✓✓",
    "catalogo.reajustar": "✓✓------",
    // Finance L; Stock L (só WaitingParts — recorte do backend)
    "os.ver": "✓✓✓✓ppLL",
    "os.criar": "✓✓✓✓✓---",
    "os.checkin": "✓✓✓-✓✓--",
    "os.atribuir": "✓✓✓✓----",
    "os.diagnosticar": "✓✓--pp--",
    // Recepção até QuoteSent; Comercial em Contact/Scheduled/QuoteSent (o status é validado pelo backend)
    "os.cancelar": "✓✓✓✓----",
    "os.reabrir": "✓✓------",
    "os.desfazer_cancelamento": "✓✓------",
    "os.entregar": { modes: "✓✓✓-f-✓-", flag: "MechanicCanDeliver" },
    "os.liberar_sem_servico": "✓✓✓-----",
    "os.alterar_prazo": "✓✓✓✓p---",
    "os.notas": "✓✓✓✓pp✓✓",
    "os.contato_registrar": "✓✓✓✓----",
    "orcamento.editar": "✓✓✓✓p---",
    "orcamento.enviar": { modes: "✓✓✓✓f---", flag: "MechanicCanSendQuote" },
    "orcamento.aprovar_manual": "✓✓✓✓----",
    "orcamento.desconto_acima_limite": "✓✓------",
    "execucao.apontar": "✓✓--pp--",
    "execucao.apontar_manual": "✓✓--p---",
    "execucao.checklist": "✓✓✓-pp--",
    "execucao.pedir_peca": "✓✓✓-pp--",
    "execucao.separar_peca": "✓✓✓----✓",
    "execucao.marcar_pronto": "✓✓--p---",
    "execucao.patio_geral": "✓✓✓-----",
    "execucao.reatribuir_lote": "✓✓------",
    "agenda.ver": "✓✓✓✓pp--",
    "agenda.editar": "✓✓✓✓----",
    "agenda.sobre_reservar": "✓✓------",
    "manutencao.ver": "✓✓✓✓✓✓--",
    "manutencao.editar_intervalos": "✓✓------",
    "manutencao.registrar_declarado": "✓✓✓✓✓---",
    "garantia.ver": "✓✓✓✓✓✓✓-",
    "garantia.acionar": "✓✓✓-✓---",
    "garantia.editar": "✓✓------",
    "lembretes.ver": "✓✓✓✓----",
    "lembretes.editar": "✓✓✓✓----",
    "radar.ver": "✓✓✓✓✓✓--",
    "radar.match": "✓✓✓✓✓✓--",
    "radar.gerar_mais": "✓✓------",
    "mensagens.templates": "✓✓✓-----",
    "mensagens.regras": "✓✓------",
    "mensagens.fila": "✓✓✓✓----",
    "mensagens.enviar_avulsa": "✓✓✓✓p-✓-",
    "notificacoes.proprias": "✓✓✓✓✓✓✓✓",
    "integracoes.ver": "✓✓------",
    "integracoes.editar": "✓✓------",
    "integracoes.testar": "✓✓------",
    "estoque.ver": "✓✓✓----✓",
    "estoque.movimentar": "✓✓-----✓",
    "estoque.comprar": "✓✓-----✓",
    "financeiro.ver": "✓✓----✓-",
    // Recepção recebe na entrega
    "financeiro.receber": "✓✓✓---✓-",
    "financeiro.pagar_depois": "✓✓----✓-",
    // Mecânico vê as próprias comissões
    "financeiro.comissoes": "✓✓--p-✓-",
    "pesquisa.ver": "✓✓✓✓----",
    "relatorios.operacional": "✓✓✓✓✓✓✓✓",
    // Comercial só Radar; Financeiro só financeiro (recorte do backend/tela)
    "relatorios.gerencial": "✓✓-✓--✓-",
    "equipe.ver": "✓✓------",
    // Gerente não cria Owner
    "equipe.editar": "✓✓------",
    "equipe.convidar": "✓✓------",
    "configuracoes.editar": "✓✓------",
    "configuracoes.modulos": "✓-------",
    "auditoria.ver": "✓✓------",
    // Níveis (NIVEIS.md; flag TiersEnabled governa o módulo inteiro, fora desta matriz).
    "niveis.ver": "✓✓✓✓✓✓✓L",
    "niveis.editar": "✓✓------",
    "niveis.marcar_vip": "✓✓------",
    // `p`: cada um sempre vê o próprio número; o do outro, só Dono e Gerente (ou mural ligado).
    "niveis.equipe_ver": "✓✓pppppp",
    // Biblioteca técnica (só link, nada hospedado): ver é de todos — diagrama na baia é ferramenta.
    "tecnico.ver": "✓✓✓✓✓✓✓✓",
    "tecnico.editar": "✓✓✓-✓---",
} satisfies Record<string, Row>;

export type PermissionKey = keyof typeof MATRIX;
/** Aceita as chaves conhecidas com autocompletar e qualquer string (constantes dos módulos). */
export type PermissionInput = PermissionKey | (string & {});

export const PERMISSION_KEYS = Object.keys(MATRIX) as PermissionKey[];

const MODE_BY_CHAR: Record<string, PermissionMode> = { "✓": "all", f: "flag", p: "own", L: "read", "-": "none" };

export interface PermissionGrant {
    mode: PermissionMode;
    flag?: PermissionFlagName;
}

function parseRow(row: Row): Record<UserRole, PermissionGrant> {
    const modes = typeof row === "string" ? row : row.modes;
    const flag = typeof row === "string" ? undefined : row.flag;
    const chars = Array.from(modes);
    if (chars.length !== USER_ROLES.length)
        throw new Error(`Linha da matriz de permissões com ${chars.length} colunas (esperado ${USER_ROLES.length}): ${modes}`);
    const grants = {} as Record<UserRole, PermissionGrant>;
    USER_ROLES.forEach((role, index) => {
        const mode = MODE_BY_CHAR[chars[index]];
        if (!mode) throw new Error(`Modo desconhecido "${chars[index]}" na matriz de permissões`);
        grants[role] = mode === "flag" ? { mode, flag } : { mode };
    });
    return grants;
}

/** Matriz expandida: chave → papel → { mode, flag? }. */
export const PERMISSOES: Record<PermissionKey, Record<UserRole, PermissionGrant>> = Object.fromEntries(
    Object.entries(MATRIX).map(([key, row]) => [key, parseRow(row as Row)]),
) as Record<PermissionKey, Record<UserRole, PermissionGrant>>;

export interface PermissionContext {
    /** Flags de TenantSettings; ausentes caem nos padrões de DOMINIO §2.2. */
    flags?: Partial<PermissionFlags>;
    /** Para modo `p`: o registro é do próprio usuário (OS atribuída a ele, próprio perfil). Sem informar, assume que sim. */
    isOwnRecord?: boolean;
    /** Para modo `L`: a ação exige escrita (então leitura não basta). */
    needsWrite?: boolean;
}

export function isPermissionKey(chave: string): chave is PermissionKey {
    return Object.prototype.hasOwnProperty.call(MATRIX, chave);
}

/** Modo bruto da matriz (sem avaliar flag/próprio). Chave desconhecida → "none". */
export function permissionMode(role: UserRole | null | undefined, chave: PermissionInput): PermissionMode {
    if (!role || !isPermissionKey(chave)) return "none";
    return PERMISSOES[chave][role]?.mode ?? "none";
}

/** Flag de TenantSettings associada à chave (modo `f`), se houver. */
export function permissionFlag(chave: PermissionInput): PermissionFlagName | undefined {
    if (!isPermissionKey(chave)) return undefined;
    const row = MATRIX[chave] as Row;
    return typeof row === "string" ? undefined : row.flag;
}

/**
 * O papel pode executar a ação? `p` vale quando `ctx.isOwnRecord` não é false; `L` vale para leitura
 * (false se `ctx.needsWrite`); `f` consulta `ctx.flags` (ou o padrão).
 */
export function can(role: UserRole | null | undefined, chave: PermissionInput, ctx?: PermissionContext): boolean {
    if (!role) return false;
    if (!isPermissionKey(chave)) {
        if (import.meta.env?.DEV) console.warn(`[permissions] chave desconhecida: ${chave}`);
        return false;
    }
    const grant = PERMISSOES[chave][role];
    switch (grant.mode) {
        case "all":
            return true;
        case "none":
            return false;
        case "own":
            return ctx?.isOwnRecord !== false;
        case "read":
            return !ctx?.needsWrite;
        case "flag": {
            const flag = grant.flag!;
            return ctx?.flags?.[flag] ?? DEFAULT_PERMISSION_FLAGS[flag];
        }
    }
}

/** Alguma das chaves é permitida. */
export function canAny(role: UserRole | null | undefined, chaves: readonly PermissionInput[], ctx?: PermissionContext): boolean {
    return chaves.some((chave) => can(role, chave, ctx));
}

/** Todas as chaves são permitidas. */
export function canAll(role: UserRole | null | undefined, chaves: readonly PermissionInput[], ctx?: PermissionContext): boolean {
    return chaves.every((chave) => can(role, chave, ctx));
}

/** O papel só tem leitura nesta chave (modo `L`) — telas escondem botões de edição. */
export function isReadOnly(role: UserRole | null | undefined, chave: PermissionInput): boolean {
    return permissionMode(role, chave) === "read";
}

/** O papel só vê o próprio (modo `p`) — listas filtram por responsável. */
export function isOwnOnly(role: UserRole | null | undefined, chave: PermissionInput): boolean {
    return permissionMode(role, chave) === "own";
}

/** Converte os parâmetros camelCase de GET /api/configuracoes nas flags de permissão. */
export function flagsFromParametros(
    p?: { mechanicSeesCustomerPhone?: boolean; mechanicCanDeliver?: boolean; mechanicCanSendQuote?: boolean } | null,
): PermissionFlags {
    return {
        MechanicSeesCustomerPhone: p?.mechanicSeesCustomerPhone ?? DEFAULT_PERMISSION_FLAGS.MechanicSeesCustomerPhone,
        MechanicCanDeliver: p?.mechanicCanDeliver ?? DEFAULT_PERMISSION_FLAGS.MechanicCanDeliver,
        MechanicCanSendQuote: p?.mechanicCanSendQuote ?? DEFAULT_PERMISSION_FLAGS.MechanicCanSendQuote,
    };
}
