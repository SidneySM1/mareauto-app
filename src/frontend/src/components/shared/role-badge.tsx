// Tarja pequena do papel, para ficar ao lado do NOME em tela que lista gente (comissões, pátio,
// níveis da equipe).
//
// Existe porque o demo passou a ter nomes de gente — "João Victor Alves" em vez de "Mecânico Demo"
// (pedido do dono em 07/12/2026). O nome de papel no lugar do nome fazia a tela parecer tela de
// teste, mas ele carregava uma informação real: quem é quem. A tarja devolve essa informação sem
// roubar o lugar da pessoa.
//
// Cor por FAMÍLIA de papel, e não uma por papel: oito cores viram confete e param de significar.
// Quem decide é a oficina — pátio (mecânico e auxiliar), atendimento (recepção e comercial),
// gestão (dono e gerente) e apoio (financeiro e estoque).
import { Badge } from "@/components/base/badges/badges";
import type { UserRole } from "@/lib/api/types";
import { roleLabel } from "@/lib/labels/base";

/** Famílias de papel → cor da tarja. */
const COR_DO_PAPEL: Record<UserRole, "gray" | "blue" | "indigo" | "success"> = {
    Owner: "indigo",
    Manager: "indigo",
    Receptionist: "blue",
    Sales: "blue",
    Mechanic: "success",
    MechanicAssistant: "success",
    Finance: "gray",
    Stock: "gray",
};

export interface RoleBadgeProps {
    papel: UserRole | null | undefined;
    /** Rótulo já pronto do backend (`papelRotulo`), quando a resposta o trouxer. */
    rotulo?: string | null;
    size?: "sm" | "md";
    className?: string;
}

/**
 * A tarja. Devolve `null` sem papel — a tela não precisa de `{papel && <RoleBadge/>}` e não sobra
 * `<span>` vazio na linha.
 */
export function RoleBadge({ papel, rotulo, size = "sm", className }: RoleBadgeProps) {
    if (!papel) return null;

    return (
        <Badge type="color" color={COR_DO_PAPEL[papel] ?? "gray"} size={size} className={className}>
            {rotulo || roleLabel(papel)}
        </Badge>
    );
}
