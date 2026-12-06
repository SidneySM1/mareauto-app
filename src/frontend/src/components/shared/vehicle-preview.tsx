// Prévia do modelo: a FOTO do carro que o dono pediu para aparecer no cadastro, nos cards e no Radar.
// Contrato PLANO §3.23: `{ brand, modelFamily, year, imageUrl?, size }`.
//
// A imagem vem da rota anônima do próprio backend (`/api/vehicles/preview/imagem?brand=&model=&year=`),
// que responde `204` quando não há foto. `<img>` com 204 dispara `onError`, e aí entra o fallback:
// silhueta por categoria + a bandeira da marca (TELAS §0). Nunca fica um retângulo vazio.
import { useEffect, useState } from "react";
import { BrandLogo } from "@/components/shared/brand-logo";
import type { VehicleCategory } from "@/lib/api/types";
import { previewImageUrl } from "@/lib/api/veiculos";
import { cx } from "@/utils/cx";

export interface VehiclePreviewProps {
    brand?: string | null;
    /** Nome CURTO do modelo ("Civic"); o nome FIPE completo não tem página na Wikipedia (RN-05). */
    modelFamily?: string | null;
    year?: number | null;
    /** URL pronta (`VeiculoResumo.imagemUrl` ou imagem própria do veículo). */
    imageUrl?: string | null;
    /** Silhueta usada no fallback. */
    category?: VehicleCategory | null;
    size?: "sm" | "md" | "lg" | "xl";
    /** Mostra a bandeira da marca sobre a imagem (padrão: sim). */
    showLogo?: boolean;
    logoUrl?: string | null;
    /** Legenda discreta embaixo (ex.: "Foto: Wikipedia"). */
    caption?: string | null;
    className?: string;
}

const ALTURAS = {
    sm: "h-16",
    md: "h-28",
    lg: "h-40",
    xl: "h-56",
} as const;

export function VehiclePreview({
    brand,
    modelFamily,
    year,
    imageUrl,
    category,
    size = "md",
    showLogo = true,
    logoUrl,
    caption,
    className,
}: VehiclePreviewProps) {
    const url = imageUrl ?? previewImageUrl(brand, modelFamily, year);
    const [estado, setEstado] = useState<"carregando" | "ok" | "falhou">(url ? "carregando" : "falhou");

    // Trocar de modelo no ComboBox troca a URL: volta para "carregando" para o fade-in acontecer de novo.
    useEffect(() => setEstado(url ? "carregando" : "falhou"), [url]);

    const descricao = [brand, modelFamily, year].filter(Boolean).join(" ");

    return (
        <figure className={cx("flex flex-col gap-1.5", className)}>
            <div
                className={cx(
                    "relative w-full overflow-hidden rounded-xl bg-secondary ring-1 ring-secondary ring-inset",
                    ALTURAS[size],
                )}
            >
                {url && estado !== "falhou" && (
                    <img
                        src={url}
                        alt={descricao ? `Foto de um ${descricao}` : "Foto do modelo"}
                        loading="lazy"
                        decoding="async"
                        onLoad={() => setEstado("ok")}
                        onError={() => setEstado("falhou")}
                        className={cx(
                            "size-full object-cover transition-opacity duration-300 motion-reduce:transition-none",
                            estado === "ok" ? "opacity-100" : "opacity-0",
                        )}
                    />
                )}

                {estado !== "ok" && (
                    <div className="absolute inset-0 flex items-center justify-center">
                        <SilhuetaDoVeiculo category={category} className="h-1/2 w-auto text-fg-quaternary" />
                    </div>
                )}

                {showLogo && (brand || logoUrl) && (
                    <div className="absolute bottom-2 left-2">
                        <BrandLogo brand={brand} src={logoUrl} size={size === "sm" ? "xs" : "sm"} onPhoto />
                    </div>
                )}
            </div>

            {caption && <figcaption className="text-xs text-quaternary">{caption}</figcaption>}
        </figure>
    );
}

/**
 * Silhueta por categoria, em SVG com tokens de cor (sem imagem externa, funciona offline e nos dois
 * temas). Moto tem desenho próprio; o resto compartilha a silhueta de carro com proporções diferentes.
 */
export function SilhuetaDoVeiculo({ category, className }: { category?: VehicleCategory | null; className?: string }) {
    if (category === "Motorcycle") {
        return (
            <svg viewBox="0 0 64 36" fill="none" aria-hidden="true" className={className}>
                <circle cx="13" cy="26" r="7.5" stroke="currentColor" strokeWidth="2.5" />
                <circle cx="51" cy="26" r="7.5" stroke="currentColor" strokeWidth="2.5" />
                <path
                    d="M13 26l9-12h10l6 8h13M30 14l-4-6h8M43 22l5-9h6"
                    stroke="currentColor"
                    strokeWidth="2.5"
                    strokeLinecap="round"
                    strokeLinejoin="round"
                />
            </svg>
        );
    }

    const alto = category === "Suv" || category === "Van" || category === "LightUtility";
    const picape = category === "Pickup";

    return (
        <svg viewBox="0 0 64 28" fill="none" aria-hidden="true" className={className}>
            <path
                d={
                    picape
                        ? "M4 20h3m50 0h3M7 20V13l6-6h11l3 6h6v7M36 13h22v7"
                        : alto
                          ? "M4 20h3m50 0h3M7 20v-8l7-7h20l8 7h12v8"
                          : "M4 20h3m50 0h3M7 20v-6l9-6h18l10 6h12v6"
                }
                stroke="currentColor"
                strokeWidth="2.5"
                strokeLinecap="round"
                strokeLinejoin="round"
            />
            <circle cx="16" cy="21" r="4.5" stroke="currentColor" strokeWidth="2.5" />
            <circle cx="48" cy="21" r="4.5" stroke="currentColor" strokeWidth="2.5" />
        </svg>
    );
}
