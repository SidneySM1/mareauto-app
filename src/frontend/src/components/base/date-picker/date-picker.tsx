// Campo de data no visual do Input (Untitled UI): dia/mês/ano digitáveis e um calendário em popover.
// O valor é a data em texto "yyyy-MM-dd" ("" = vazio), o mesmo formato que a API usa.
// Popover sem animação de saída (mesmo motivo do modal.tsx).
import type { ReactNode } from "react";
import { type CalendarDate, parseDate } from "@internationalized/date";
import { Calendar as CalendarIcon, ChevronLeft, ChevronRight, XClose } from "@untitledui/icons";
import {
    Button as AriaButton,
    Calendar as AriaCalendar,
    CalendarCell as AriaCalendarCell,
    CalendarGrid as AriaCalendarGrid,
    CalendarGridBody as AriaCalendarGridBody,
    CalendarGridHeader as AriaCalendarGridHeader,
    CalendarHeaderCell as AriaCalendarHeaderCell,
    DateInput as AriaDateInput,
    DatePicker as AriaDatePicker,
    DateSegment as AriaDateSegment,
    Dialog as AriaDialog,
    Group as AriaGroup,
    Heading as AriaHeading,
    Label as AriaLabel,
    Popover as AriaPopover,
} from "react-aria-components";
import { HintText } from "@/components/base/input/hint-text";
import { Label } from "@/components/base/input/label";
import { cx } from "@/utils/cx";

const toValue = (text: string): CalendarDate | null => {
    try {
        return text ? parseDate(text) : null;
    } catch {
        return null;
    }
};

interface DatePickerProps {
    label: string;
    /** "yyyy-MM-dd" ou "" (vazio). */
    value: string;
    onChange: (value: string) => void;
    /** Menor data aceita ("yyyy-MM-dd"). */
    minValue?: string;
    isRequired?: boolean;
    isInvalid?: boolean;
    hint?: ReactNode;
    className?: string;
    /** Rótulo só para leitores de tela (quem usa desenha o próprio rótulo). */
    hideLabel?: boolean;
}

export function DatePicker({ label, value, onChange, minValue, isRequired, isInvalid, hint, className, hideLabel }: DatePickerProps) {
    return (
        <AriaDatePicker
            value={toValue(value)}
            onChange={(date) => onChange(date ? date.toString() : "")}
            minValue={minValue ? toValue(minValue) : undefined}
            isRequired={isRequired}
            isInvalid={isInvalid}
            granularity="day"
            className={cx("flex w-full flex-col gap-1.5", className)}
        >
            {hideLabel ? (
                <AriaLabel className="sr-only">{label}</AriaLabel>
            ) : (
                <Label isRequired={isRequired} isInvalid={isInvalid}>
                    {label}
                </Label>
            )}
            <AriaGroup
                className={cx(
                    "flex w-full items-center gap-2 rounded-lg bg-primary px-3 py-2 shadow-xs ring-1 ring-primary ring-inset focus-within:ring-2 focus-within:ring-brand",
                    isInvalid && "ring-error_subtle focus-within:ring-error",
                )}
            >
                <AriaButton
                    aria-label="Abrir calendário"
                    className="-m-1 flex shrink-0 cursor-pointer rounded-sm p-1 text-fg-quaternary outline-hidden hover:text-fg-quaternary_hover"
                >
                    <CalendarIcon className="size-5" />
                </AriaButton>
                <AriaDateInput className="flex flex-1 text-md text-primary">
                    {(segment) => (
                        <AriaDateSegment
                            segment={segment}
                            className="rounded-xs px-px tabular-nums outline-hidden data-[focused]:bg-brand-solid data-[focused]:text-white data-[placeholder]:text-placeholder data-[type=literal]:px-0 data-[type=literal]:text-placeholder"
                        />
                    )}
                </AriaDateInput>
                {value && (
                    <button
                        type="button"
                        aria-label="Limpar data"
                        onClick={() => onChange("")}
                        className="flex shrink-0 cursor-pointer rounded-sm text-fg-quaternary outline-focus-ring hover:text-fg-quaternary_hover focus-visible:outline-2"
                    >
                        <XClose className="size-4" />
                    </button>
                )}
            </AriaGroup>
            {hint && <HintText isInvalid={isInvalid}>{hint}</HintText>}
            <AriaPopover placement="bottom start" offset={6} className="duration-150 animate-in fade-in zoom-in-95">
                <AriaDialog aria-label={label} className="rounded-xl bg-primary p-4 shadow-xl ring-1 ring-secondary_alt outline-hidden">
                    <AriaCalendar className="flex flex-col gap-3">
                        <header className="flex items-center justify-between gap-2">
                            <AriaButton
                                slot="previous"
                                aria-label="Mês anterior"
                                className="flex size-8 cursor-pointer items-center justify-center rounded-md text-fg-quaternary outline-hidden hover:bg-primary_hover hover:text-fg-quaternary_hover focus-visible:ring-2 focus-visible:ring-brand"
                            >
                                <ChevronLeft className="size-5" />
                            </AriaButton>
                            <AriaHeading className="text-sm font-semibold text-secondary first-letter:uppercase" />
                            <AriaButton
                                slot="next"
                                aria-label="Próximo mês"
                                className="flex size-8 cursor-pointer items-center justify-center rounded-md text-fg-quaternary outline-hidden hover:bg-primary_hover hover:text-fg-quaternary_hover focus-visible:ring-2 focus-visible:ring-brand"
                            >
                                <ChevronRight className="size-5" />
                            </AriaButton>
                        </header>
                        <AriaCalendarGrid weekdayStyle="short" className="border-separate border-spacing-0.5">
                            <AriaCalendarGridHeader>
                                {(day) => (
                                    <AriaCalendarHeaderCell className="size-10 text-sm font-medium text-secondary capitalize">
                                        {day.slice(0, 3)}
                                    </AriaCalendarHeaderCell>
                                )}
                            </AriaCalendarGridHeader>
                            <AriaCalendarGridBody>
                                {(date) => (
                                    <AriaCalendarCell
                                        date={date}
                                        className="data-[disabled]:text-disabled data-[unavailable]:text-disabled flex size-10 cursor-pointer items-center justify-center rounded-full text-sm text-secondary outline-hidden hover:bg-primary_hover data-[disabled]:cursor-default data-[disabled]:hover:bg-transparent data-[focus-visible]:ring-2 data-[focus-visible]:ring-brand data-[outside-month]:text-quaternary data-[selected]:bg-brand-solid data-[selected]:font-medium data-[selected]:text-white data-[today]:font-semibold data-[today]:text-brand-secondary"
                                    />
                                )}
                            </AriaCalendarGridBody>
                        </AriaCalendarGrid>
                    </AriaCalendar>
                </AriaDialog>
            </AriaPopover>
        </AriaDatePicker>
    );
}
