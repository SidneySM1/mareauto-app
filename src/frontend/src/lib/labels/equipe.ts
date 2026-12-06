// Rótulos pt-BR do módulo `equipe` (CONTEXTO §6). Espelha `MareAuto.API.Common.Rotulos.Equipe`.
// Os rótulos de papel (`roleLabel`) são da fundação (`src/lib/labels.ts`) e não se repetem aqui.
import { type Densidade, type MembroStatus, type TemaPreferido, MEMBRO_STATUSES } from "@/lib/api/equipe";
import { USER_ROLES, type UserRole } from "@/lib/api/types";
// Importa do arquivo da fundação, NÃO do barril "@/lib/labels": o barril re-exporta este
// arquivo, e o ciclo deixaria roleLabel indefinido na avaliação do módulo.
import { roleLabel } from "@/lib/labels/base";

export const MEMBRO_STATUS_LABELS: Record<MembroStatus, string> = {
    Ativo: "Ativo",
    Inativo: "Inativo",
    ConvitePendente: "Convite pendente",
    ConviteVencido: "Convite vencido",
};

/** Cor do Badge por status (TELAS §3.25): vencido é aviso, não erro — ainda dá para reenviar. */
export const MEMBRO_STATUS_COLORS: Record<MembroStatus, "success" | "gray" | "blue" | "warning"> = {
    Ativo: "success",
    Inativo: "gray",
    ConvitePendente: "blue",
    ConviteVencido: "warning",
};

export const membroStatusLabel = (status: MembroStatus) => MEMBRO_STATUS_LABELS[status] ?? status;

export const TEMA_LABELS: Record<TemaPreferido, string> = {
    light: "Claro",
    dark: "Escuro",
    system: "Do sistema",
};

export const DENSIDADE_LABELS: Record<Densidade, string> = {
    confortavel: "Confortável",
    compacta: "Compacta",
};

/** Items de `Select` ({ id, label }) — ordem canônica O G R C M A F E. */
export const PAPEL_ITEMS: { id: UserRole; label: string }[] = USER_ROLES.map((papel) => ({ id: papel, label: roleLabel(papel) }));

/** Papéis que o ator pode atribuir: só o dono cria outro dono (REQUISITOS §3). */
export function papeisAtribuiveis(papelDoAtor: UserRole | null | undefined) {
    return papelDoAtor === "Owner" ? PAPEL_ITEMS : PAPEL_ITEMS.filter((p) => p.id !== "Owner");
}

export const STATUS_FILTER_ITEMS: { id: MembroStatus | "todos"; label: string }[] = [
    { id: "todos", label: "Todos" },
    ...MEMBRO_STATUSES.map((s) => ({ id: s, label: MEMBRO_STATUS_LABELS[s] })),
];

export const TEMA_ITEMS: { id: TemaPreferido; label: string }[] = [
    { id: "system", label: TEMA_LABELS.system },
    { id: "light", label: TEMA_LABELS.light },
    { id: "dark", label: TEMA_LABELS.dark },
];

export const DENSIDADE_ITEMS: { id: Densidade; label: string }[] = [
    { id: "confortavel", label: DENSIDADE_LABELS.confortavel },
    { id: "compacta", label: DENSIDADE_LABELS.compacta },
];

/** "há 3 dias" / "nunca entrou" para a coluna de último acesso. */
export function ultimoAcessoLabel(iso: string | null | undefined): string {
    if (!iso) return "Nunca entrou";
    const data = new Date(iso);
    if (Number.isNaN(data.getTime())) return "—";
    const dias = Math.floor((Date.now() - data.getTime()) / 86_400_000);
    if (dias <= 0) return "Hoje";
    if (dias === 1) return "Ontem";
    if (dias < 30) return `Há ${dias} dias`;
    return data.toLocaleDateString("pt-BR", { day: "2-digit", month: "2-digit", year: "numeric" });
}
