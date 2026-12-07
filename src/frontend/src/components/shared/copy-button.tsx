// Botão "copiar" com confirmação visível. Existe porque o padrão já se repetia em três lugares
// (BR Code do PIX, linha digitável do boleto, URL de webhook) e cada um tinha o seu `useState` de
// "copiado".
//
// A confirmação não é enfeite: no celular, `navigator.clipboard` pode falhar em silêncio (origem
// http pelo IP da rede, permissão negada), e um botão que não dá sinal nenhum deixa a pessoa
// clicando. Falhando, o aviso manda selecionar o texto à mão — por isso quem usa este botão sempre
// deixa o valor à mostra ao lado.
import { useEffect, useRef, useState } from "react";
import { Check, Copy01 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { notify } from "@/lib/notify";
import { copyText } from "@/utils/copy-text";

/** Quanto tempo o botão fica dizendo "Copiado!" antes de voltar. */
const CONFIRMACAO_MS = 2_500;

export interface CopyButtonProps {
    texto: string;
    rotulo?: string;
    size?: "sm" | "md" | "lg";
    color?: "primary" | "secondary" | "tertiary";
    className?: string;
}

export function CopyButton({ texto, rotulo = "Copiar", size = "sm", color = "secondary", className }: CopyButtonProps) {
    const [copiado, setCopiado] = useState(false);
    const timer = useRef<ReturnType<typeof setTimeout> | null>(null);

    useEffect(() => () => void (timer.current && clearTimeout(timer.current)), []);

    async function copiar() {
        try {
            await copyText(texto);
            setCopiado(true);
            if (timer.current) clearTimeout(timer.current);
            timer.current = setTimeout(() => setCopiado(false), CONFIRMACAO_MS);
        } catch {
            notify.warning("Não deu para copiar", "Selecione o texto ao lado e copie na mão.");
        }
    }

    return (
        <Button
            size={size}
            color={copiado ? "secondary" : color}
            iconLeading={copiado ? Check : Copy01}
            onClick={copiar}
            className={className ?? "min-h-11 w-max"}
        >
            {copiado ? "Copiado!" : rotulo}
        </Button>
    );
}
