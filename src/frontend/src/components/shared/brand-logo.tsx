// Bandeira (logo) da marca. A imagem vem SEMPRE da rota do próprio backend
// (`/api/vehicles/brands/{marca}/logo`), que é anônima, cacheada 7 dias e nunca devolve 404 — o
// último degrau da cadeia é um SVG com as iniciais gerado no servidor (INTEGRACOES §6).
// O front nunca chama cdn.simpleicons.org nem upload.wikimedia.org (CONTEXTO §4.6).
import { useState } from "react";
import { brandLogoUrl } from "@/lib/api/veiculos";
import { cx } from "@/utils/cx";

export interface BrandLogoProps {
    brand?: string | null;
    /** URL pronta (ex.: `VeiculoResumo.logoUrl`); sem ela, montada a partir de `brand`. */
    src?: string | null;
    size?: "xs" | "sm" | "md" | "lg";
    /** Fundo branco em círculo — para logo sobre foto do carro. */
    onPhoto?: boolean;
    className?: string;
}

const TAMANHOS = {
    xs: "size-5",
    sm: "size-6",
    md: "size-8",
    lg: "size-12",
} as const;

export function BrandLogo({ brand, src, size = "md", onPhoto, className }: BrandLogoProps) {
    const [falhou, setFalhou] = useState(false);
    const url = src ?? brandLogoUrl(brand);
    const iniciais = (brand ?? "").trim().slice(0, 2).toUpperCase() || "?";

    const base = cx(
        "inline-flex shrink-0 items-center justify-center overflow-hidden rounded-full",
        TAMANHOS[size],
        onPhoto ? "bg-primary ring-1 ring-secondary" : "bg-secondary",
        className,
    );

    // Sem URL ou com erro de carga: mesma marca em texto, para o card não ficar com um buraco.
    if (!url || falhou) {
        return (
            <span className={base} aria-label={brand ?? "Marca"} title={brand ?? undefined}>
                <span className="text-[0.625rem] font-semibold text-tertiary">{iniciais}</span>
            </span>
        );
    }

    return (
        <span className={base} title={brand ?? undefined}>
            <img
                src={url}
                alt={brand ? `Logo ${brand}` : "Logo da marca"}
                loading="lazy"
                decoding="async"
                onError={() => setFalhou(true)}
                className="size-full object-contain p-0.5"
            />
        </span>
    );
}
