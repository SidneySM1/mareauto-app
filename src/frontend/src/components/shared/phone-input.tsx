// Campo de telefone pt-BR (contrato de TELAS §4; dono: módulo `clientes`). Máscara enquanto digita
// "(85) 99999-0000", validação com DDD real e indicador de WhatsApp. O valor sai SEMPRE no formato da
// API (E.164 sem "+", ex. "5585999990000") ou null quando inválido/vazio — quem usa nunca precisa
// pensar em máscara. O toggle "tem WhatsApp" é opcional e só aparece com `onWhatsAppChange`.
import { type ReactNode, useEffect, useState } from "react";
import { MessageChatCircle, Phone } from "@untitledui/icons";
import { Input } from "@/components/base/input/input";
import { Toggle } from "@/components/base/toggle/toggle";
import { formatPhone, isMobilePhone, isValidPhone, phoneDigits, toE164 } from "@/utils/phone";
import { cx } from "@/utils/cx";

export interface PhoneInputProps {
    /** E.164 sem "+" ("5585999990000"), mascarado ou vazio — tudo é aceito. */
    value: string | null | undefined;
    /** E.164 sem "+" quando válido; null enquanto incompleto ou inválido. */
    onChange: (e164: string | null, raw: string) => void;
    label?: string;
    placeholder?: string;
    hint?: ReactNode;
    isRequired?: boolean;
    isDisabled?: boolean;
    /** Erro vindo de fora (ex.: `fields.telefone` da API). Tem prioridade sobre a validação local. */
    error?: string | null;
    /** Mostra "Telefone inválido" sozinho depois que o campo perde o foco. */
    validateOnBlur?: boolean;
    autoFocus?: boolean;
    name?: string;
    className?: string;
    /** Estado do "tem WhatsApp"; com `onWhatsAppChange`, renderiza o toggle abaixo do campo. */
    hasWhatsApp?: boolean;
    onWhatsAppChange?: (value: boolean) => void;
}

export function PhoneInput({
    value,
    onChange,
    label = "Telefone",
    placeholder = "(85) 99999-0000",
    hint,
    isRequired,
    isDisabled,
    error,
    validateOnBlur = true,
    autoFocus,
    name = "telefone",
    className,
    hasWhatsApp,
    onWhatsAppChange,
}: PhoneInputProps) {
    // Estado local porque o que a pessoa vê é a máscara, e o que sai é E.164.
    const [text, setText] = useState(() => formatPhone(value));
    const [touched, setTouched] = useState(false);

    // Valor trocado de fora (preenchimento pelo lookup, reset do formulário): resincroniza — mas não
    // enquanto a pessoa digita, para a máscara não brigar com o cursor.
    useEffect(() => {
        const external = formatPhone(value);
        if (phoneDigits(external) !== phoneDigits(text)) setText(external);
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [value]);

    const digits = phoneDigits(text);
    const valid = isValidPhone(text);
    const localError = touched && validateOnBlur && digits.length > 0 && !valid ? "Telefone inválido. Confira o DDD e o número." : null;
    const shownError = error ?? localError;
    const mobile = isMobilePhone(text);

    function handleChange(next: string) {
        const masked = formatPhone(next);
        setText(masked);
        onChange(toE164(masked), masked);
    }

    return (
        <div className={cx("flex flex-col gap-2", className)}>
            <Input
                label={label}
                name={name}
                type="tel"
                inputMode="tel"
                autoComplete="tel"
                icon={Phone}
                size="md"
                placeholder={placeholder}
                value={text}
                onChange={handleChange}
                onBlur={() => setTouched(true)}
                isRequired={isRequired}
                isDisabled={isDisabled}
                isInvalid={!!shownError}
                autoFocus={autoFocus}
                hint={shownError ?? hint}
            />

            {onWhatsAppChange ? (
                <Toggle
                    size="sm"
                    switchFirst
                    label="Tem WhatsApp"
                    // Fixo não recebe WhatsApp: avisa em vez de deixar a pessoa marcar e a mensagem falhar depois.
                    hint={valid && !mobile ? "Este número é fixo e não recebe mensagens." : undefined}
                    isSelected={!!hasWhatsApp}
                    isDisabled={isDisabled || (valid && !mobile)}
                    onChange={onWhatsAppChange}
                />
            ) : (
                hasWhatsApp && <WhatsAppIndicator />
            )}
        </div>
    );
}

/** Selo "recebe WhatsApp" para listas e fichas (somente leitura). */
export function WhatsAppIndicator({ className }: { className?: string }) {
    return (
        <span className={cx("inline-flex items-center gap-1 text-xs font-medium text-success-primary", className)}>
            <MessageChatCircle className="size-3.5" />
            WhatsApp
        </span>
    );
}
