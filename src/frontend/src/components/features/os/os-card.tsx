// Card da OS (TELAS §3.4): placa, família do modelo, cliente, responsável, prazo e os ícones que o
// pátio lê de longe — atraso, cliente aguardando, orçamento pendente. Serve ao kanban (desktop) e à
// MobileList (celular), por isso é compacto e não tem largura própria.
import type { FC, ReactNode } from "react";
import { AlertTriangle, Clock, CurrencyDollarCircle, User01 } from "@untitledui/icons";
import { Avatar } from "@/components/base/avatar/avatar";
import { SelosDoCliente } from "@/components/features/niveis/selo-de-nivel";
import { PlateBadge } from "@/components/shared/plate-badge";
import { StatusBadge } from "@/components/shared/status-badge";
import type { OsResumo } from "@/lib/api/types";
import { SERVICE_ORDER_PRIORITY_LABELS } from "@/lib/labels/base";
import { moneyLabel, prazoRelativo } from "@/lib/labels/os";
import { cx } from "@/utils/cx";

export interface OsCardProps {
    os: OsResumo;
    /** No kanban o status é a própria coluna: não repete o selo. */
    hideStatus?: boolean;
    /** Mostra o total (lista/tabela); no pátio o valor não interessa ao mecânico. */
    showTotal?: boolean;
    className?: string;
}

export function OsCard({ os, hideStatus, showTotal, className }: OsCardProps) {
    return (
        <div className={cx("flex min-w-0 flex-col gap-1.5", className)}>
            <div className="flex items-center justify-between gap-2">
                <div className="flex min-w-0 items-center gap-2">
                    <PlateBadge plate={os.veiculo.placa} format={os.veiculo.formatoPlaca} size="sm" />
                    <span className="truncate text-sm font-semibold text-primary">{os.veiculo.familia || os.veiculo.modelo}</span>
                </div>
                <span className="shrink-0 text-xs text-quaternary tabular-nums">#{os.numero}</span>
            </div>

            {/* Cliente + selo de nível (API §25). `min-w-0` com `truncate` no nome e o selo
                `shrink-0`: em 390 px quem encurta é o nome, nunca a placa nem o selo — e com o
                módulo desligado `SelosDoCliente` não renderiza nada, então a linha não muda. */}
            <p className="flex min-w-0 flex-wrap items-center gap-x-2 gap-y-1 text-sm text-tertiary">
                <span className="min-w-0 truncate">{os.cliente.nome}</span>
                <SelosDoCliente selo={os.cliente.selo} nomeVip={os.cliente.selo?.vipNome} corVip={os.cliente.selo?.vipCor} size="sm" />
            </p>

            <div className="flex flex-wrap items-center gap-1.5">
                {!hideStatus && <StatusBadge status={os.status} size="sm" />}

                {os.clienteAguardando && (
                    <Marca tom="warning" icone={User01}>
                        Aguardando
                    </Marca>
                )}
                {os.atrasada && (
                    <Marca tom="error" icone={AlertTriangle}>
                        Atrasada
                    </Marca>
                )}
                {os.temOrcamentoPendente && (
                    <Marca tom="brand" icone={CurrencyDollarCircle}>
                        Orçamento pendente
                    </Marca>
                )}
                {os.prioridade && os.prioridade !== "Normal" && (
                    <Marca tom="error" icone={AlertTriangle}>
                        {SERVICE_ORDER_PRIORITY_LABELS[os.prioridade]}
                    </Marca>
                )}
            </div>

            <div className="flex items-center justify-between gap-2">
                <span className={cx("flex items-center gap-1 text-xs", os.atrasada ? "text-error-primary" : "text-tertiary")}>
                    <Clock className="size-3.5 shrink-0" />
                    {prazoRelativo(os.prazo)}
                </span>
                <div className="flex items-center gap-2">
                    {showTotal && os.total > 0 && <span className="text-xs font-medium text-secondary tabular-nums">{moneyLabel(os.total)}</span>}
                    {os.mecanico && <Avatar size="xs" src={os.mecanico.avatarUrl ?? undefined} alt={os.mecanico.nome} initials={iniciais(os.mecanico.nome)} />}
                </div>
            </div>
        </div>
    );
}

const TONS = {
    warning: "bg-warning-primary text-warning-primary",
    error: "bg-error-primary text-error-primary",
    brand: "bg-brand-primary text-brand-secondary",
} as const;

function Marca({ tom, icone: Icone, children }: { tom: keyof typeof TONS; icone: FC<{ className?: string }>; children: ReactNode }) {
    return (
        <span className={cx("flex items-center gap-1 rounded-full px-1.5 py-0.5 text-xs font-medium", TONS[tom])}>
            <Icone className="size-3 shrink-0" />
            {children}
        </span>
    );
}

export function iniciais(nome: string) {
    const partes = nome.trim().split(/\s+/);
    return ((partes[0]?.[0] ?? "") + (partes.length > 1 ? (partes[partes.length - 1][0] ?? "") : "")).toUpperCase();
}
