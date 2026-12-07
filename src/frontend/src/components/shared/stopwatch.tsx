// Cronômetro do pátio. Contrato PLANO §3.23: `Stopwatch { startedAt, accumulatedMinutes, onPause, onResume }`.
//
// O RELÓGIO É O DO SERVIDOR (RN-21): `startedAt` vem da API e o componente só conta a diferença até
// agora. Nunca guarda "quando eu comecei" no cliente — o celular do mecânico na oficina costuma
// estar com a hora errada, e dois aparelhos dariam durações diferentes para o mesmo serviço.
//
// Alvos ≥ 56 px: é uma tela de oficina, usada com a mão suja e no celular (TELAS §3.3).
import { useEffect, useState } from "react";
import { Clock, PauseCircle, Play } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { cronometroLabel, duracaoLabel, segundosDecorridos } from "@/lib/labels/execucao";
import { cx } from "@/utils/cx";

export interface StopwatchProps {
    /** ISO UTC do servidor; `null` = cronômetro parado. */
    startedAt?: string | null;
    /** Minutos já apontados na OS (todos os apontamentos fechados). */
    accumulatedMinutes?: number;
    onPause?: () => void;
    onResume?: () => void;
    isBusy?: boolean;
    /** "card" (dentro do card do pátio) ou "bar" (faixa fixa no topo da aba Execução). */
    variant?: "card" | "bar";
    /** Esconde os botões (gerente vendo o card de outra pessoa). */
    readOnly?: boolean;
    className?: string;
}

export function Stopwatch({
    startedAt,
    accumulatedMinutes = 0,
    onPause,
    onResume,
    isBusy,
    variant = "card",
    readOnly,
    className,
}: StopwatchProps) {
    const ativo = !!startedAt;
    const [segundos, setSegundos] = useState(() => segundosDecorridos(startedAt));

    // Um tique por segundo só enquanto roda: parado não há o que atualizar (e poupa bateria).
    useEffect(() => {
        if (!startedAt) {
            setSegundos(0);
            return;
        }
        setSegundos(segundosDecorridos(startedAt));
        const id = window.setInterval(() => setSegundos(segundosDecorridos(startedAt)), 1000);
        return () => window.clearInterval(id);
    }, [startedAt]);

    const sessao = cronometroLabel(segundos);
    const totalComSessao = accumulatedMinutes + (ativo ? Math.floor(segundos / 60) : 0);

    return (
        <div
            className={cx(
                "flex items-center gap-3",
                variant === "bar"
                    ? "rounded-xl bg-secondary px-4 py-3 ring-1 ring-secondary ring-inset"
                    : "rounded-xl bg-secondary px-3 py-2",
                className,
            )}
            role="timer"
            aria-live="off"
        >
            <div className="flex min-w-0 flex-1 items-center gap-3">
                <span
                    className={cx(
                        "flex size-10 shrink-0 items-center justify-center rounded-full",
                        ativo ? "bg-brand-solid text-primary_on-brand" : "bg-tertiary text-fg-quaternary",
                    )}
                    aria-hidden="true"
                >
                    <Clock className="size-5" />
                </span>
                <div className="min-w-0">
                    <p className={cx("font-semibold tabular-nums text-primary", variant === "bar" ? "text-display-xs" : "text-lg")}>
                        {ativo ? sessao : duracaoLabel(accumulatedMinutes)}
                    </p>
                    <p className="truncate text-xs text-tertiary">
                        {ativo ? `nesta sessão · ${duracaoLabel(totalComSessao)} no total` : "parado"}
                    </p>
                </div>
            </div>

            {!readOnly && (ativo ? onPause : onResume) && (
                <Button
                    size="lg"
                    color={ativo ? "secondary" : "primary"}
                    className="min-h-14 min-w-14 px-5"
                    iconLeading={ativo ? PauseCircle : Play}
                    isLoading={isBusy}
                    onClick={ativo ? onPause : onResume}
                >
                    {ativo ? "Pausar" : "Retomar"}
                </Button>
            )}
        </div>
    );
}
