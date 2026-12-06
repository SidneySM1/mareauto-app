// Bolinha com a cor atual que abre o Color picker da Untitled num popover (Marca e editor de modelo).
import { Button as AriaButton, Dialog as AriaDialog, DialogTrigger as AriaDialogTrigger, Popover as AriaPopover } from "react-aria-components";
import { ColorPicker } from "@/components/application/color-picker/color-picker";
import { cx } from "@/utils/cx";

/** Devolve sempre #RRGGBB em maiúsculas. */
export function ColorSwatchPicker({ value, onChange, isDisabled }: { value: string; onChange: (hex: string) => void; isDisabled?: boolean }) {
    return (
        <AriaDialogTrigger>
            <AriaButton
                aria-label="Escolher cor"
                isDisabled={isDisabled}
                className={cx(
                    "size-6 cursor-pointer rounded-full ring-1 ring-primary outline-focus-ring ring-inset focus-visible:outline-2 focus-visible:outline-offset-2",
                    isDisabled && "cursor-not-allowed opacity-50",
                )}
                style={{ backgroundColor: value }}
            />
            {/* Picker alto (área, matiz, formato e cores salvas): abre para onde houver espaço e, se mesmo assim não couber, rola em vez de cortar */}
            <AriaPopover placement="right" offset={12} containerPadding={16} className="overflow-y-auto rounded-2xl">
                <AriaDialog aria-label="Cor principal" className="outline-hidden">
                    <ColorPicker.Dialog className="p-4">
                        <ColorPicker.Provider value={value} onChange={(color) => onChange(color.toString("hex").toUpperCase())}>
                            <ColorPicker />
                        </ColorPicker.Provider>
                    </ColorPicker.Dialog>
                </AriaDialog>
            </AriaPopover>
        </AriaDialogTrigger>
    );
}
