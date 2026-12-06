// Chips de data rápida (TELAS §3.5 passo 5, §3.12): Hoje · Amanhã · 2 dias · Escolher (+ hora opcional).
// Emite data local `YYYY-MM-DD` ou, com `withTime`, ISO UTC completo (como a API espera).
import { useMemo, useState } from "react";
import { Calendar } from "@untitledui/icons";
import { ChipGroup } from "@/components/shared/chip-group";
import { cx } from "@/utils/cx";

export type DateChipKey = "today" | "tomorrow" | "in2days" | "custom";

export interface DateChipsProps {
    /** `YYYY-MM-DD` ou ISO completo; null = sem prazo. */
    value: string | null;
    onChange: (value: string | null) => void;
    /** Inclui o campo de hora e emite ISO UTC (padrão false → só a data). */
    withTime?: boolean;
    /** Hora padrão ao escolher um chip com `withTime` (padrão "18:00"). */
    defaultTime?: string;
    options?: DateChipKey[];
    /** Permite limpar (chip "Sem prazo"). */
    allowClear?: boolean;
    "aria-label"?: string;
    className?: string;
}

const pad = (n: number) => String(n).padStart(2, "0");

/** Date → "YYYY-MM-DD" no fuso local. */
export function toLocalDateString(date: Date): string {
    return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}

function addDays(base: Date, days: number) {
    const d = new Date(base);
    d.setDate(d.getDate() + days);
    return d;
}

/** Parte da data (local) de um valor `YYYY-MM-DD` ou ISO. */
function datePart(value: string | null): string | null {
    if (!value) return null;
    if (/^\d{4}-\d{2}-\d{2}$/.test(value)) return value;
    const d = new Date(value);
    return Number.isNaN(d.getTime()) ? null : toLocalDateString(d);
}

function timePart(value: string | null, fallback: string): string {
    if (!value || /^\d{4}-\d{2}-\d{2}$/.test(value)) return fallback;
    const d = new Date(value);
    return Number.isNaN(d.getTime()) ? fallback : `${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

const LABELS: Record<DateChipKey, string> = { today: "Hoje", tomorrow: "Amanhã", in2days: "2 dias", custom: "Escolher" };

export function DateChips({
    value,
    onChange,
    withTime = false,
    defaultTime = "18:00",
    options = ["today", "tomorrow", "in2days", "custom"],
    allowClear,
    className,
    ...props
}: DateChipsProps) {
    const today = useMemo(() => new Date(), []);
    const presets = useMemo(
        () => ({
            today: toLocalDateString(today),
            tomorrow: toLocalDateString(addDays(today, 1)),
            in2days: toLocalDateString(addDays(today, 2)),
        }),
        [today],
    );

    const currentDate = datePart(value);
    const currentTime = timePart(value, defaultTime);
    const matchedPreset = (Object.keys(presets) as (keyof typeof presets)[]).find((key) => presets[key] === currentDate);
    const [customOpen, setCustomOpen] = useState(!!currentDate && !matchedPreset);
    const selected: string | null = !currentDate ? (allowClear ? "none" : null) : customOpen || !matchedPreset ? "custom" : matchedPreset;

    const emit = (date: string | null, time: string) => {
        if (!date) return onChange(null);
        if (!withTime) return onChange(date);
        const [h, m] = time.split(":").map(Number);
        const [y, mo, d] = date.split("-").map(Number);
        onChange(new Date(y, mo - 1, d, h || 0, m || 0).toISOString());
    };

    return (
        <div className={cx("flex flex-col gap-3", className)}>
            <ChipGroup
                aria-label={props["aria-label"] ?? "Prazo"}
                value={selected}
                allowEmpty={false}
                options={[
                    ...(allowClear ? [{ id: "none", label: "Sem prazo" }] : []),
                    ...options.map((key) => ({ id: key, label: LABELS[key], icon: key === "custom" ? Calendar : undefined })),
                ]}
                onChange={(id) => {
                    if (id === "none") {
                        setCustomOpen(false);
                        return onChange(null);
                    }
                    if (id === "custom") {
                        setCustomOpen(true);
                        return;
                    }
                    setCustomOpen(false);
                    if (id) emit(presets[id as keyof typeof presets], currentTime);
                }}
            />
            {(selected === "custom" || (withTime && currentDate)) && (
                <div className="flex flex-wrap gap-3">
                    {selected === "custom" && (
                        <label className="flex flex-col gap-1.5 text-sm font-medium text-secondary">
                            Data
                            <input
                                type="date"
                                value={currentDate ?? ""}
                                min={presets.today}
                                onChange={(event) => emit(event.target.value || null, currentTime)}
                                className="min-h-11 rounded-lg bg-primary px-3 text-md text-primary shadow-xs ring-1 ring-primary outline-hidden ring-inset focus-visible:ring-2 focus-visible:ring-brand"
                            />
                        </label>
                    )}
                    {withTime && currentDate && (
                        <label className="flex flex-col gap-1.5 text-sm font-medium text-secondary">
                            Hora
                            <input
                                type="time"
                                value={currentTime}
                                step={900}
                                onChange={(event) => emit(currentDate, event.target.value || defaultTime)}
                                className="min-h-11 rounded-lg bg-primary px-3 text-md text-primary shadow-xs ring-1 ring-primary outline-hidden ring-inset focus-visible:ring-2 focus-visible:ring-brand"
                            />
                        </label>
                    )}
                </div>
            )}
        </div>
    );
}
