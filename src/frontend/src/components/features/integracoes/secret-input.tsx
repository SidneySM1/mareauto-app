// Campo de segredo write-only (INT-01): o valor gravado NUNCA volta do servidor, então o campo
// nasce vazio e "deixar em branco" significa "mantenha o que já está lá". Para apagar existe o
// botão Apagar, que marca o campo em `limparSegredos`.
// O olho só revela o que o usuário está digitando agora — nunca o que estava salvo.
import { useState } from "react";
import { Eye, EyeOff, ReverseLeft, Trash01 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { segredoHint } from "@/lib/labels/integracoes";
import type { SegredoResumo } from "@/lib/api/integracoes";

export interface SecretInputProps {
    label: string;
    campo: string;
    resumo: SegredoResumo | undefined;
    valor: string;
    marcadoParaLimpar: boolean;
    onChange: (valor: string) => void;
    onLimpar: (limpar: boolean) => void;
    placeholder?: string;
    /** Linha extra de orientação (ex.: o aviso de token de instância). */
    hint?: string;
    isDisabled?: boolean;
}

export function SecretInput({
    label,
    campo,
    resumo,
    valor,
    marcadoParaLimpar,
    onChange,
    onLimpar,
    placeholder,
    hint,
    isDisabled,
}: SecretInputProps) {
    const [revelado, setRevelado] = useState(false);
    const configurado = resumo?.configurado === true;

    const ajuda = marcadoParaLimpar
        ? "Vai ser apagado ao salvar."
        : valor
          ? "Vai substituir o valor gravado ao salvar."
          : (hint ?? segredoHint(resumo?.final4));

    return (
        <div className="flex flex-col gap-1.5">
            <div className="flex items-end gap-2">
                <Input
                    className="flex-1"
                    label={label}
                    name={campo}
                    type={revelado ? "text" : "password"}
                    autoComplete="off"
                    value={valor}
                    onChange={onChange}
                    isDisabled={isDisabled || marcadoParaLimpar}
                    placeholder={placeholder ?? (configurado ? "••••••••  (deixe em branco para manter)" : "Cole o valor aqui")}
                    hint={ajuda}
                />
                <Button
                    size="md"
                    color="tertiary"
                    aria-label={revelado ? "Esconder o que estou digitando" : "Mostrar o que estou digitando"}
                    iconLeading={revelado ? EyeOff : Eye}
                    onClick={() => setRevelado((v) => !v)}
                    isDisabled={isDisabled || marcadoParaLimpar || !valor}
                    className="min-h-11 min-w-11"
                />
            </div>

            {configurado && (
                <div>
                    {marcadoParaLimpar ? (
                        <Button size="sm" color="link-gray" iconLeading={ReverseLeft} onClick={() => onLimpar(false)} isDisabled={isDisabled}>
                            Não apagar
                        </Button>
                    ) : (
                        <Button
                            size="sm"
                            color="link-destructive"
                            iconLeading={Trash01}
                            onClick={() => {
                                onChange("");
                                onLimpar(true);
                            }}
                            isDisabled={isDisabled}
                        >
                            Apagar o valor gravado
                        </Button>
                    )}
                </div>
            )}
        </div>
    );
}
