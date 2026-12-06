// StatusBadge {status} (PLANO §3.23) — selo de status da OS com a cor semântica de `labels/base`.
// Dono: módulo `os`; usado pela lista, kanban, detalhe, pátio, agenda, radar e Início.
import type { ReactNode } from "react";
import { Badge, BadgeWithDot } from "@/components/base/badges/badges";
import type { ServiceOrderStatus } from "@/lib/api/types";
import { SERVICE_ORDER_STATUS_COLORS, SERVICE_ORDER_STATUS_LABELS } from "@/lib/labels/base";

export interface StatusBadgeProps {
    status: ServiceOrderStatus;
    size?: "sm" | "md" | "lg";
    /** Bolinha antes do texto: fica mais legível em listas longas de status parecidos. */
    withDot?: boolean;
    /** Sobrepõe o rótulo (ex.: rótulo em linguagem de cliente na página pública). */
    label?: ReactNode;
    className?: string;
}

export function StatusBadge({ status, size = "md", withDot, label, className }: StatusBadgeProps) {
    const color = SERVICE_ORDER_STATUS_COLORS[status] ?? "gray";
    const texto = label ?? SERVICE_ORDER_STATUS_LABELS[status] ?? status;

    if (withDot) {
        return (
            <BadgeWithDot type="pill-color" color={color} size={size} className={className}>
                {texto}
            </BadgeWithDot>
        );
    }

    return (
        <Badge type="pill-color" color={color} size={size} className={className}>
            {texto}
        </Badge>
    );
}
