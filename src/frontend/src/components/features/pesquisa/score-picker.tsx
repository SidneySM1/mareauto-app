// Seletor de nota 0–10 do NPS (TELAS §3.32). É o componente que o cliente da oficina toca no celular,
// dentro do WebView do WhatsApp, então ele manda nas decisões:
//
//  · duas linhas de 6 e 5 botões (0–5 / 6–10) — em 390 px cada alvo fica com ~56 px de largura e
//    altura mínima de 56, bem acima dos 44 px exigidos, e a tela inteira cabe sem rolagem;
//  · uma mão só: a grade fica na metade de baixo do card e nada depende de hover;
//  · as pontas ganham legenda ("Não recomendaria" / "Recomendaria com certeza"), porque número solto
//    sem âncora faz o cliente chutar;
//  · teclado e leitor de tela: é um radiogroup de verdade (react-aria), navegável por setas.
import { Radio as AriaRadio, RadioGroup as AriaRadioGroup } from "react-aria-components";
import { cx } from "@/utils/cx";
import { npsCategoryDe } from "@/lib/labels/pesquisa";

const NOTAS = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10] as const;

/** Cor da nota selecionada pela faixa do NPS — a mesma do chip na tela interna. */
const SELECIONADA: Record<"Promoter" | "Passive" | "Detractor", string> = {
    Promoter: "border-transparent bg-success-solid text-white",
    Passive: "border-transparent bg-warning-solid text-white",
    Detractor: "border-transparent bg-error-solid text-white",
};

export interface ScorePickerProps {
    value: number | null;
    onChange: (nota: number) => void;
    isDisabled?: boolean;
    "aria-label": string;
    /** Só leitura: mostra a nota escolhida sem permitir trocar (pesquisa já respondida). */
    readOnly?: boolean;
    className?: string;
}

export function ScorePicker({ value, onChange, isDisabled, readOnly, className, ...props }: ScorePickerProps) {
    return (
        <div className={cx("flex flex-col gap-2", className)}>
            <AriaRadioGroup
                aria-label={props["aria-label"]}
                value={value === null ? null : String(value)}
                onChange={(nota) => onChange(Number(nota))}
                isDisabled={isDisabled || readOnly}
                className="flex flex-col gap-2"
            >
                {/* 6 + 5 botões: a quebra em 5/6 mantém os alvos largos no celular e a leitura em duas linhas. */}
                <div className="grid grid-cols-6 gap-2">
                    {NOTAS.slice(0, 6).map((nota) => (
                        <NotaBotao key={nota} nota={nota} selecionada={value === nota} />
                    ))}
                </div>
                <div className="grid grid-cols-5 gap-2">
                    {NOTAS.slice(6).map((nota) => (
                        <NotaBotao key={nota} nota={nota} selecionada={value === nota} />
                    ))}
                </div>
            </AriaRadioGroup>

            <div className="flex justify-between text-xs text-tertiary">
                <span>0 · Não recomendaria</span>
                <span>10 · Com certeza</span>
            </div>
        </div>
    );
}

function NotaBotao({ nota, selecionada }: { nota: number; selecionada: boolean }) {
    return (
        <AriaRadio
            value={String(nota)}
            aria-label={`Nota ${nota}`}
            className={cx(
                // min-h-14 = 56px: alvo confortável de polegar, acima do mínimo de 44px.
                "flex min-h-14 cursor-pointer items-center justify-center rounded-xl border border-secondary bg-primary",
                "text-lg font-semibold text-primary tabular-nums transition select-none",
                "outline-hidden data-[focus-visible]:ring-2 data-[focus-visible]:ring-brand",
                "data-[disabled]:cursor-default data-[disabled]:opacity-60",
                "data-[pressed]:scale-[0.97]",
                selecionada && SELECIONADA[npsCategoryDe(nota)],
            )}
        >
            {nota}
        </AriaRadio>
    );
}
