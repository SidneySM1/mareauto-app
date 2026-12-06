// Card de veículo (TELAS §4). Contrato PLANO §3.23: `{ vehicle: VeiculoResumo, customer?, compact, actions? }`.
// Mostra prévia + bandeira + placa + família/ano + km; `compact` serve para listas densas (Radar,
// seletor na OS) e o modo completo para a lista de veículos no celular.
import type { ReactNode } from "react";
import { Link } from "react-router";
import { Badge } from "@/components/base/badges/badges";
import { BrandLogo } from "@/components/shared/brand-logo";
import { PlateBadge } from "@/components/shared/plate-badge";
import { VehiclePreview } from "@/components/shared/vehicle-preview";
import type { VeiculoResumo } from "@/lib/api/types";
import { formatKm } from "@/utils/km";
import { cx } from "@/utils/cx";

export interface VehicleCardCustomer {
    id?: string;
    nome: string;
    telefoneMascarado?: string | null;
}

export interface VehicleCardProps {
    vehicle: VeiculoResumo;
    customer?: VehicleCardCustomer | null;
    /** Linha compacta (sem foto grande), para listas e seletores. */
    compact?: boolean;
    /** Botões à direita. */
    actions?: ReactNode;
    /** Vira link para a ficha quando informado (ou usa `/veiculos/{id}` com `linkToFicha`). */
    href?: string;
    linkToFicha?: boolean;
    /** Texto discreto no pé do card (ex.: "Última visita: 12/08/2026"). */
    footer?: ReactNode;
    /** Selo à direita do título (ex.: situação do veículo). */
    badge?: ReactNode;
    className?: string;
}

export function VehicleCard({
    vehicle,
    customer,
    compact,
    actions,
    href,
    linkToFicha,
    footer,
    badge,
    className,
}: VehicleCardProps) {
    const destino = href ?? (linkToFicha ? `/veiculos/${vehicle.id}` : undefined);
    const titulo = [vehicle.familia || vehicle.modelo, vehicle.anoModelo].filter(Boolean).join(" ");

    const conteudo = (
        <>
            {compact ? (
                <BrandLogo brand={vehicle.marca} src={vehicle.logoUrl} size="md" />
            ) : (
                <VehiclePreview
                    brand={vehicle.marca}
                    modelFamily={vehicle.familia}
                    year={vehicle.anoModelo}
                    imageUrl={vehicle.imagemUrl}
                    logoUrl={vehicle.logoUrl}
                    category={vehicle.categoria}
                    size="sm"
                    className="w-28 shrink-0"
                />
            )}

            <div className="flex min-w-0 flex-1 flex-col gap-1">
                <div className="flex flex-wrap items-center gap-2">
                    <PlateBadge plate={vehicle.placa} format={vehicle.formatoPlaca} size="sm" />
                    {badge}
                </div>

                <p className="truncate text-sm font-semibold text-primary">
                    {vehicle.marca} {titulo}
                </p>

                <p className="truncate text-xs text-tertiary">
                    {[customer?.nome, vehicle.cor, vehicle.kmAtual !== null ? formatKm(vehicle.kmAtual) : null]
                        .filter(Boolean)
                        .join(" · ")}
                </p>

                {footer && <div className="text-xs text-quaternary">{footer}</div>}
            </div>

            {actions && <div className="flex shrink-0 items-center gap-1">{actions}</div>}
        </>
    );

    const classes = cx(
        "flex items-center gap-3 rounded-xl bg-primary p-3 ring-1 ring-secondary ring-inset",
        destino && "outline-focus-ring transition hover:bg-primary_hover focus-visible:outline-2",
        className,
    );

    // Link só quando há destino: alvo de toque do card inteiro ≥ 44 px (TELAS §0).
    if (destino) {
        return (
            <Link to={destino} className={cx(classes, "min-h-16")} aria-label={`Ver o veículo ${vehicle.placaFormatada ?? titulo}`}>
                {conteudo}
            </Link>
        );
    }

    return <div className={classes}>{conteudo}</div>;
}

/** Selo de situação pronto para o `badge` do card. */
export function VehicleStatusBadge({ label, color }: { label: string; color: "success" | "gray" | "error" | "warning" }) {
    return (
        <Badge color={color} size="sm" type="pill-color">
            {label}
        </Badge>
    );
}
