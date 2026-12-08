// Retrato do carro em tamanho de avatar, para linha de lista (pedido do dono em 07/12/2026:
// "uma foto do carro ao menos (se tiver) se não, deixe só silhueta, tipo como se fosse avatar,
// com hover mostrando mais fotos do carro, se tiver").
//
// A regra é deliberada e diferente da do `VehiclePreview`: aqui NÃO entra a foto do modelo vinda da
// Wikipedia. Numa lista, uma foto de catálogo no lugar do carro do cliente engana — o olho lê
// "é este carro" e passa adiante. Sem foto real, a silhueta diz a verdade: ainda não temos foto
// deste carro.
import { useState } from "react";
import { BrandLogo } from "@/components/shared/brand-logo";
import { HoverCard } from "@/components/shared/hover-card";
import { SilhuetaDoVeiculo } from "@/components/shared/vehicle-preview";
import type { VehicleCategory } from "@/lib/api/types";
import type { FotoDoCarro } from "@/lib/api/veiculos";
import { cx } from "@/utils/cx";

export interface VehicleAvatarProps {
    /** A foto REAL do carro. `null` → silhueta (nunca a imagem do modelo). */
    fotoUrl?: string | null;
    /** Outras fotos da mesma entrada, para o popover. */
    fotos?: FotoDoCarro[];
    category?: VehicleCategory | null;
    brand?: string | null;
    logoUrl?: string | null;
    /** Descrição para leitor de tela ("Honda Civic 2008"). */
    descricao?: string | null;
    size?: "sm" | "md";
    className?: string;
}

const TAMANHOS = { sm: "size-10", md: "size-12" } as const;

export function VehicleAvatar({ fotoUrl, fotos = [], category, brand, logoUrl, descricao, size = "sm", className }: VehicleAvatarProps) {
    // A URL pode 404 (arquivo apagado do storage com a linha ainda no banco): cai na silhueta em vez
    // de deixar o ícone de imagem quebrada na linha.
    const [falhou, setFalhou] = useState(false);
    const temFoto = Boolean(fotoUrl) && !falhou;

    const avatar = (
        <span
            className={cx(
                "relative flex shrink-0 items-center justify-center overflow-hidden rounded-lg bg-secondary ring-1 ring-secondary ring-inset",
                TAMANHOS[size],
                className,
            )}
        >
            {temFoto ? (
                <img
                    src={fotoUrl!}
                    alt={descricao ? `Foto do ${descricao}` : "Foto do veículo"}
                    loading="lazy"
                    decoding="async"
                    onError={() => setFalhou(true)}
                    className="size-full object-cover"
                />
            ) : (
                <SilhuetaDoVeiculo category={category} className="h-1/2 w-auto text-fg-quaternary" />
            )}

            {/* A bandeira entra como selo do avatar: a marca continua reconhecível de longe, que é o
                que a linha perdia ao trocar o logo pela foto. */}
            {(brand || logoUrl) && (
                <span className="absolute right-0 bottom-0 flex size-4 items-center justify-center rounded-tl-md bg-primary/90">
                    <BrandLogo brand={brand} src={logoUrl} size="xs" className="size-3.5!" />
                </span>
            )}
        </span>
    );

    // Sem outras fotos não há o que mostrar: o popover não abre, em vez de abrir vazio.
    const outras = fotos.filter((f) => f.url !== fotoUrl);
    if (outras.length === 0) return avatar;

    return (
        <HoverCard conteudo={<GaleriaDoHover principal={fotoUrl} fotos={fotos} descricao={descricao} />} placement="right">
            {avatar}
        </HoverCard>
    );
}

/**
 * O conteúdo do popover: as fotos daquela entrada em grade, com o ângulo embaixo de cada uma.
 * O ângulo importa — "dianteira direita" é o que a oficina fala quando discute um risco no para-choque.
 */
function GaleriaDoHover({ principal, fotos, descricao }: { principal?: string | null; fotos: FotoDoCarro[]; descricao?: string | null }) {
    const entrada = fotos.find((f) => f.osNumero !== null);

    return (
        <div className="flex w-68 flex-col gap-2">
            <p className="text-xs font-semibold text-primary">
                {descricao || "Veículo"}
                {entrada?.osNumero ? <span className="font-normal text-tertiary"> · entrada #{entrada.osNumero}</span> : null}
            </p>

            <div className="grid grid-cols-2 gap-2">
                {fotos.slice(0, 4).map((foto) => (
                    <figure key={foto.id} className="flex flex-col gap-0.5">
                        <img
                            src={foto.url}
                            alt={foto.anguloRotulo ? `${descricao ?? "Veículo"} — ${foto.anguloRotulo}` : "Foto do veículo"}
                            loading="lazy"
                            decoding="async"
                            className={cx(
                                "aspect-4/3 w-full rounded-md object-cover ring-1 ring-secondary ring-inset",
                                foto.url === principal && "ring-2 ring-brand",
                            )}
                        />
                        {foto.anguloRotulo && <figcaption className="truncate text-[11px] text-quaternary">{foto.anguloRotulo}</figcaption>}
                    </figure>
                ))}
            </div>

            <p className="text-[11px] text-quaternary">Fotos da entrada. Abra a ficha para ver todas.</p>
        </div>
    );
}
