// Sinônimos como chips editáveis (TELAS §3.18): "pastilha", "jogo de pastilhas". Entram no SearchText
// do backend, então é o que faz a busca achar o item pelo nome que a oficina usa no dia a dia.
import { type KeyboardEvent, useState } from "react";
import { Plus, XClose } from "@untitledui/icons";
import { Input as AriaInput, Group as AriaGroup, Label as AriaLabel, TextField as AriaTextField } from "react-aria-components";
import { HintText } from "@/components/base/input/hint-text";

export interface SynonymsInputProps {
    value: string[];
    onChange: (value: string[]) => void;
    label?: string;
    hint?: string;
    /** Máximo aceito pelo backend. */
    max?: number;
}

export function SynonymsInput({ value, onChange, label = "Outros nomes", hint, max = 10 }: SynonymsInputProps) {
    const [texto, setTexto] = useState("");

    const adicionar = () => {
        const novo = texto.trim();
        if (!novo) return;
        const existe = value.some((v) => v.toLowerCase() === novo.toLowerCase());
        if (!existe && value.length < max) onChange([...value, novo]);
        setTexto("");
    };

    const teclado = (e: KeyboardEvent<HTMLInputElement>) => {
        if (e.key === "Enter" || e.key === ",") {
            e.preventDefault();
            adicionar();
        } else if (e.key === "Backspace" && texto === "" && value.length > 0) {
            onChange(value.slice(0, -1));
        }
    };

    return (
        <div className="flex flex-col gap-1.5">
            <AriaTextField value={texto} onChange={setTexto} className="flex flex-col gap-1.5">
                <AriaLabel className="text-sm font-medium text-secondary">{label}</AriaLabel>
                <AriaGroup
                    className={({ isFocusWithin }) =>
                        `flex h-11 items-center gap-2 rounded-lg bg-primary px-3 shadow-xs ring-1 ring-primary ring-inset ${isFocusWithin ? "ring-2 ring-brand" : ""}`
                    }
                >
                    <AriaInput
                        onKeyDown={teclado}
                        placeholder={value.length >= max ? `Máximo de ${max}` : "Digite e aperte Enter"}
                        disabled={value.length >= max}
                        className="min-w-0 flex-1 bg-transparent text-md text-primary outline-hidden placeholder:text-placeholder disabled:text-disabled"
                    />
                    <button
                        type="button"
                        aria-label="Adicionar nome"
                        onClick={adicionar}
                        disabled={!texto.trim() || value.length >= max}
                        className="flex size-8 shrink-0 items-center justify-center rounded text-fg-quaternary outline-focus-ring hover:text-fg-quaternary_hover focus-visible:outline-2 disabled:text-fg-disabled"
                    >
                        <Plus className="size-4" />
                    </button>
                </AriaGroup>
            </AriaTextField>

            {value.length > 0 && (
                <ul className="flex flex-wrap gap-2">
                    {value.map((sinonimo) => (
                        <li key={sinonimo}>
                            <span className="flex items-center gap-1 rounded-full bg-secondary py-1 pr-1 pl-2.5 text-sm text-secondary ring-1 ring-secondary ring-inset">
                                {sinonimo}
                                <button
                                    type="button"
                                    aria-label={`Remover ${sinonimo}`}
                                    onClick={() => onChange(value.filter((v) => v !== sinonimo))}
                                    className="flex size-6 items-center justify-center rounded-full text-fg-quaternary outline-focus-ring hover:bg-primary_hover hover:text-fg-quaternary_hover focus-visible:outline-2"
                                >
                                    <XClose className="size-3.5" />
                                </button>
                            </span>
                        </li>
                    ))}
                </ul>
            )}

            {hint && <HintText>{hint}</HintText>}
        </div>
    );
}
