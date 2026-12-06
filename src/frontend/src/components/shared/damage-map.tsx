// DamageMap — silhueta do veículo com as 18 zonas tocáveis de DOMINIO §2.6 (TELAS §3.8).
// Tocar numa zona abre a folha com tipo, severidade, "já existia" (padrão sim) e foto; a lista das
// avarias fica abaixo. Vista de cima (planta): é o desenho que a recepção entende sem legenda.
// Alvos de toque de ~44 px vêm das caixas de `DAMAGE_ZONES` sobre um SVG 100×100.
import { useState } from "react";
import { Plus, Trash01 } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Toggle } from "@/components/base/toggle/toggle";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { CameraCapture } from "@/components/shared/camera-capture";
import { ChipGroup } from "@/components/shared/chip-group";
import type { DamageSeverity, DamageType } from "@/lib/api/types";
import { DAMAGE_SEVERITY_COLORS, DAMAGE_SEVERITY_LABELS, DAMAGE_TYPE_LABELS, DAMAGE_ZONES, damageZoneLabel } from "@/lib/labels/os";
import { cx } from "@/utils/cx";

export interface DamageMapItem {
    /** Chave local ou id do servidor. */
    key: string;
    zona: string;
    tipo: DamageType;
    severidade: DamageSeverity;
    descricao?: string | null;
    preExistente: boolean;
    /** Foto da avaria (preview local ou URL do anexo). */
    fotoUrl?: string | null;
    anexoId?: string | null;
    /** Arquivo ainda não enviado (o pai cuida do upload). */
    file?: File;
}

export interface DamageMapProps {
    items: DamageMapItem[];
    onAdd?: (item: Omit<DamageMapItem, "key">) => void;
    onRemove?: (key: string) => void;
    /** Só leitura: impressão, página pública, papel sem permissão. */
    readOnly?: boolean;
    className?: string;
}

const TIPOS: DamageType[] = ["Scratch", "Dent", "Crack", "Paint", "Missing", "Wear"];
const SEVERIDADES: DamageSeverity[] = ["Light", "Medium", "Severe"];

export function DamageMap({ items, onAdd, onRemove, readOnly, className }: DamageMapProps) {
    const [zona, setZona] = useState<string | null>(null);
    const [tipo, setTipo] = useState<DamageType>("Scratch");
    const [severidade, setSeveridade] = useState<DamageSeverity>("Light");
    const [preExistente, setPreExistente] = useState(true);
    const [descricao, setDescricao] = useState("");
    const [foto, setFoto] = useState<{ file: File; url: string } | null>(null);

    const porZona = new Map<string, number>();
    for (const item of items) porZona.set(item.zona, (porZona.get(item.zona) ?? 0) + 1);

    function abrir(codigo: string) {
        if (readOnly) return;
        setZona(codigo);
        setTipo("Scratch");
        setSeveridade("Light");
        setPreExistente(true);
        setDescricao("");
        setFoto(null);
    }

    function salvar() {
        if (!zona) return;
        onAdd?.({
            zona,
            tipo,
            severidade,
            preExistente,
            descricao: descricao.trim() || null,
            fotoUrl: foto?.url ?? null,
            file: foto?.file,
        });
        setZona(null);
    }

    return (
        <div className={cx("flex flex-col gap-4 lg:flex-row lg:items-start lg:gap-6", className)}>
            {/* Silhueta + zonas */}
            <div className="relative mx-auto w-full max-w-xs lg:max-w-sm">
                <svg viewBox="0 0 100 100" className="w-full" role="img" aria-label="Silhueta do veículo vista de cima">
                    {/* Carroceria */}
                    <rect x="18" y="2" width="64" height="91" rx="14" className="fill-secondary stroke-fg-quaternary" strokeWidth="0.6" />
                    {/* Capô, teto, porta-malas */}
                    <rect x="30" y="12" width="40" height="14" rx="4" className="fill-primary stroke-fg-quaternary" strokeWidth="0.4" />
                    <rect x="32" y="34" width="36" height="24" rx="4" className="fill-primary stroke-fg-quaternary" strokeWidth="0.4" />
                    <rect x="30" y="68" width="40" height="15" rx="4" className="fill-primary stroke-fg-quaternary" strokeWidth="0.4" />
                    {/* Para-brisas */}
                    <path d="M32 26 L68 26 L64 33 L36 33 Z" className="fill-secondary stroke-fg-quaternary" strokeWidth="0.4" />
                    <path d="M36 59 L64 59 L68 66 L32 66 Z" className="fill-secondary stroke-fg-quaternary" strokeWidth="0.4" />
                </svg>

                {DAMAGE_ZONES.map((z) => {
                    const quantas = porZona.get(z.code) ?? 0;
                    return (
                        <button
                            key={z.code}
                            type="button"
                            onClick={() => abrir(z.code)}
                            disabled={readOnly}
                            aria-label={`${z.label}${quantas ? ` · ${quantas} avaria${quantas > 1 ? "s" : ""}` : ""}`}
                            title={z.label}
                            style={{ left: `${z.x}%`, top: `${z.y}%`, width: `${z.w}%`, height: `${z.h}%` }}
                            className={cx(
                                "absolute flex min-h-[28px] min-w-[28px] items-center justify-center rounded-md text-[10px] font-semibold outline-focus-ring",
                                "focus-visible:outline-2",
                                quantas
                                    ? "bg-error-solid/80 text-fg-white"
                                    : readOnly
                                      ? "bg-transparent"
                                      : "bg-brand-solid/0 ring-1 ring-brand/30 ring-inset hover:bg-brand-solid/15",
                            )}
                        >
                            {quantas || (readOnly ? "" : <Plus className="size-3 text-fg-brand-primary opacity-60" />)}
                        </button>
                    );
                })}
            </div>

            {/* Lista das avarias */}
            <div className="flex min-w-0 flex-1 flex-col gap-2">
                <p className="text-sm font-semibold text-primary">
                    {items.length === 0 ? "Nenhuma avaria registrada" : `${items.length} ${items.length === 1 ? "avaria" : "avarias"}`}
                </p>
                {items.length === 0 && !readOnly && <p className="text-sm text-tertiary">Toque na parte do carro onde está a marca.</p>}

                <ul className="flex flex-col gap-2">
                    {items.map((item) => (
                        <li key={item.key} className="flex items-start gap-3 rounded-lg bg-secondary p-2">
                            {item.fotoUrl && <img src={item.fotoUrl} alt="" loading="lazy" className="size-14 shrink-0 rounded-md object-cover" />}
                            <div className="flex min-w-0 flex-1 flex-col gap-0.5">
                                <span className="truncate text-sm font-medium text-primary">{damageZoneLabel(item.zona)}</span>
                                <div className="flex flex-wrap items-center gap-1.5">
                                    <Badge size="sm" color="gray" type="modern">
                                        {DAMAGE_TYPE_LABELS[item.tipo]}
                                    </Badge>
                                    <Badge size="sm" color={DAMAGE_SEVERITY_COLORS[item.severidade]} type="pill-color">
                                        {DAMAGE_SEVERITY_LABELS[item.severidade]}
                                    </Badge>
                                    <span className="text-xs text-tertiary">{item.preExistente ? "Já existia" : "Nova"}</span>
                                </div>
                                {item.descricao && <span className="text-xs text-tertiary">{item.descricao}</span>}
                            </div>
                            {!readOnly && onRemove && (
                                <button
                                    type="button"
                                    aria-label={`Remover avaria em ${damageZoneLabel(item.zona)}`}
                                    onClick={() => onRemove(item.key)}
                                    className="flex size-11 shrink-0 items-center justify-center rounded-md text-fg-quaternary outline-focus-ring hover:text-fg-error-primary focus-visible:outline-2"
                                >
                                    <Trash01 className="size-4" />
                                </button>
                            )}
                        </li>
                    ))}
                </ul>
            </div>

            <BottomSheet
                open={!!zona}
                onClose={() => setZona(null)}
                title={zona ? damageZoneLabel(zona) : ""}
                description="O que tem nessa parte?"
                footer={
                    <div className="flex flex-col gap-2 sm:flex-row-reverse">
                        <Button size="lg" className="min-h-12 sm:w-44" onClick={salvar}>
                            Registrar avaria
                        </Button>
                        <Button size="lg" color="secondary" className="min-h-12 sm:w-32" onClick={() => setZona(null)}>
                            Cancelar
                        </Button>
                    </div>
                }
            >
                <div className="flex flex-col gap-4">
                    <div className="flex flex-col gap-2">
                        <span className="text-sm font-medium text-secondary">Tipo</span>
                        <ChipGroup
                            aria-label="Tipo de avaria"
                            options={TIPOS.map((t) => ({ id: t, label: DAMAGE_TYPE_LABELS[t] }))}
                            value={tipo}
                            onChange={(id) => {
                                if (id) setTipo(id as DamageType);
                            }}
                            allowEmpty={false}
                            size="md"
                        />
                    </div>

                    <div className="flex flex-col gap-2">
                        <span className="text-sm font-medium text-secondary">Gravidade</span>
                        <ChipGroup
                            aria-label="Gravidade da avaria"
                            options={SEVERIDADES.map((s) => ({ id: s, label: DAMAGE_SEVERITY_LABELS[s] }))}
                            value={severidade}
                            onChange={(id) => {
                                if (id) setSeveridade(id as DamageSeverity);
                            }}
                            allowEmpty={false}
                            size="md"
                        />
                    </div>

                    <Toggle
                        size="md"
                        label="Já existia antes de entrar"
                        hint="Protege a oficina e o cliente. Padrão: sim."
                        isSelected={preExistente}
                        onChange={setPreExistente}
                    />

                    <Input
                        label="Observação (opcional)"
                        size="md"
                        maxLength={200}
                        value={descricao}
                        placeholder="Ex.: risco de uns 10 cm"
                        onChange={(v: string) => setDescricao(v)}
                    />

                    {foto ? (
                        <div className="flex items-center gap-3">
                            <img src={foto.url} alt="" className="size-20 rounded-lg object-cover" />
                            <Button size="sm" color="link-gray" className="min-h-11" onClick={() => setFoto(null)}>
                                Trocar foto
                            </Button>
                        </div>
                    ) : (
                        <CameraCapture
                            multiple={false}
                            label="Fotografar a avaria"
                            onCapture={(files) => {
                                const file = files[0];
                                if (file) setFoto({ file, url: URL.createObjectURL(file) });
                            }}
                        />
                    )}
                </div>
            </BottomSheet>
        </div>
    );
}
