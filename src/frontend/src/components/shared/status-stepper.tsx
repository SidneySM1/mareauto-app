// StatusStepper {status, compact} (PLANO §3.23) — a trilha da OS (Recebido → … → Entregue).
// Três modos: horizontal (desktop), `compact` (celular: só o passo atual e o próximo) e `vertical`
// (página pública `/p/os/:token`, TELAS §3.32, com rótulo em linguagem de cliente).
// `WaitingParts` e `Cancelled` não são passos: aparecem como nota sobre o passo em que a OS parou.
import { Check, Clock, XClose } from "@untitledui/icons";
import type { ServiceOrderStatus } from "@/lib/api/types";
import { SERVICE_ORDER_STATUS_LABELS } from "@/lib/labels/base";
import { STATUS_PUBLICO_HINTS, STATUS_PUBLICO_LABELS, STATUS_STEPPER_FLOW } from "@/lib/labels/os";
import { cx } from "@/utils/cx";

export interface StatusStepperProps {
    status: ServiceOrderStatus;
    /** Celular: mostra só "passo atual → próximo" em uma linha. */
    compact?: boolean;
    /** Página pública: lista vertical com uma frase por etapa. */
    vertical?: boolean;
    /** Usa os rótulos em linguagem de cliente (`STATUS_PUBLICO_LABELS`). */
    publico?: boolean;
    /** Datas por status, quando disponíveis (`{ CheckedIn: "2026-12-06T…" }`). */
    datas?: Partial<Record<ServiceOrderStatus, string | null>>;
    className?: string;
}

type Estado = "done" | "current" | "todo";

/** Status "fora do fluxo" param a trilha no passo anterior e ganham a nota. */
function indiceDoStatus(status: ServiceOrderStatus): number {
    const direto = STATUS_STEPPER_FLOW.indexOf(status);
    if (direto >= 0) return direto;
    // Aguardando peças fica onde a execução estava; Contato/Agendado antes de tudo; Cancelado onde parou.
    if (status === "WaitingParts") return STATUS_STEPPER_FLOW.indexOf("InProgress");
    if (status === "Contact" || status === "Scheduled") return -1;
    return -1;
}

function rotulo(status: ServiceOrderStatus, publico?: boolean) {
    return publico ? (STATUS_PUBLICO_LABELS[status] ?? status) : (SERVICE_ORDER_STATUS_LABELS[status] ?? status);
}

function horaCurta(iso?: string | null) {
    if (!iso) return null;
    const d = new Date(iso);
    if (Number.isNaN(d.getTime())) return null;
    return d.toLocaleString("pt-BR", { day: "2-digit", month: "2-digit", hour: "2-digit", minute: "2-digit" });
}

export function StatusStepper({ status, compact, vertical, publico, datas, className }: StatusStepperProps) {
    const atual = indiceDoStatus(status);
    const cancelada = status === "Cancelled";
    const aguardandoPeca = status === "WaitingParts";

    const passos = STATUS_STEPPER_FLOW.map((s, i) => ({
        status: s,
        estado: (cancelada ? (i < atual ? "done" : "todo") : i < atual ? "done" : i === atual ? "current" : "todo") as Estado,
    }));

    // ── Celular: uma linha só, "onde está → o que vem" ─────────────────────
    if (compact) {
        const proximo = atual >= 0 ? STATUS_STEPPER_FLOW[atual + 1] : STATUS_STEPPER_FLOW[0];
        return (
            <div className={cx("flex items-center gap-2 text-sm", className)} aria-label="Etapa da ordem de serviço">
                <span className={cx("font-semibold", cancelada ? "text-error-primary" : "text-brand-secondary")}>{rotulo(status, publico)}</span>
                {!cancelada && proximo && (
                    <>
                        <span aria-hidden="true" className="text-quaternary">
                            →
                        </span>
                        <span className="text-tertiary">{rotulo(proximo, publico)}</span>
                    </>
                )}
            </div>
        );
    }

    // ── Página pública: vertical, com frase por etapa ──────────────────────
    if (vertical) {
        return (
            <ol className={cx("flex flex-col", className)}>
                {passos.map((passo, i) => {
                    const ultimo = i === passos.length - 1;
                    const quando = horaCurta(datas?.[passo.status]);
                    return (
                        <li key={passo.status} className="flex gap-3">
                            <div className="flex flex-col items-center">
                                <Marcador estado={passo.estado} cancelada={cancelada && passo.estado === "current"} />
                                {!ultimo && <span className={cx("w-0.5 flex-1", passo.estado === "done" ? "bg-brand-solid" : "bg-tertiary")} />}
                            </div>
                            <div className={cx("flex min-w-0 flex-col pb-5", ultimo && "pb-0")}>
                                <span
                                    className={cx(
                                        "text-md font-semibold",
                                        passo.estado === "current" ? "text-brand-secondary" : passo.estado === "done" ? "text-primary" : "text-quaternary",
                                    )}
                                >
                                    {rotulo(passo.status, publico)}
                                </span>
                                {passo.estado === "current" && <span className="text-sm text-tertiary">{STATUS_PUBLICO_HINTS[status]}</span>}
                                {quando && <span className="text-xs text-quaternary tabular-nums">{quando}</span>}
                            </div>
                        </li>
                    );
                })}
                {(aguardandoPeca || cancelada) && <Nota status={status} />}
            </ol>
        );
    }

    // ── Desktop: horizontal ────────────────────────────────────────────────
    return (
        <div className={cx("flex flex-col gap-2", className)}>
            <ol className="flex items-center gap-1 overflow-x-auto" aria-label="Etapas da ordem de serviço">
                {passos.map((passo, i) => (
                    <li key={passo.status} className="flex min-w-0 shrink-0 items-center gap-1">
                        <div className="flex items-center gap-1.5">
                            <Marcador estado={passo.estado} cancelada={cancelada && i === atual} />
                            <span
                                className={cx(
                                    "text-xs whitespace-nowrap",
                                    passo.estado === "current"
                                        ? "font-semibold text-brand-secondary"
                                        : passo.estado === "done"
                                          ? "text-secondary"
                                          : "text-quaternary",
                                )}
                            >
                                {rotulo(passo.status, publico)}
                            </span>
                        </div>
                        {i < passos.length - 1 && (
                            <span aria-hidden="true" className={cx("h-0.5 w-5 rounded-full", passo.estado === "done" ? "bg-brand-solid" : "bg-tertiary")} />
                        )}
                    </li>
                ))}
            </ol>
            {(aguardandoPeca || cancelada) && <Nota status={status} />}
        </div>
    );
}

function Marcador({ estado, cancelada }: { estado: Estado; cancelada?: boolean }) {
    if (cancelada) {
        return (
            <span className="flex size-5 shrink-0 items-center justify-center rounded-full bg-error-solid text-fg-white">
                <XClose className="size-3" />
            </span>
        );
    }
    if (estado === "done") {
        return (
            <span className="flex size-5 shrink-0 items-center justify-center rounded-full bg-brand-solid text-fg-white">
                <Check className="size-3" />
            </span>
        );
    }
    if (estado === "current") {
        return (
            <span className="flex size-5 shrink-0 items-center justify-center rounded-full bg-brand-primary ring-2 ring-brand">
                <span className="size-2 rounded-full bg-brand-solid" />
            </span>
        );
    }
    return <span className="size-5 shrink-0 rounded-full bg-tertiary ring-1 ring-secondary ring-inset" />;
}

function Nota({ status }: { status: ServiceOrderStatus }) {
    const erro = status === "Cancelled";
    return (
        <p
            className={cx(
                "flex items-center gap-1.5 rounded-lg px-2.5 py-1.5 text-xs",
                erro ? "bg-error-primary text-error-primary" : "bg-warning-primary text-warning-primary",
            )}
        >
            {erro ? <XClose className="size-3.5 shrink-0" /> : <Clock className="size-3.5 shrink-0" />}
            {erro ? "Este atendimento foi cancelado." : "Parado aguardando peça."}
        </p>
    );
}
