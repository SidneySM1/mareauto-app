// Sino de notificações (MSG-07; TELAS §3.27): contador com polling de 30 s, popover com as 8 últimas
// no desktop e deep link obrigatório. Também publica o total em `navBadges` para a casca (sidebar,
// MoreSheet, barra inferior) mostrar o badge sem conhecer este módulo.
//
// INTEGRADOR: este componente SUBSTITUI o sino placeholder da navegação. Plugue-o no cabeçalho
// (`components/features/navigation/mobile-header.tsx` e `app-sidebar.tsx`); o arquivo de navegação
// não foi editado por este módulo.
import { useEffect, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { AlertCircle, AlertTriangle, Bell01, CheckDone01 } from "@untitledui/icons";
import { DialogTrigger as AriaDialogTrigger, Popover as AriaPopover, Button as AriaButton, Dialog as AriaDialog } from "react-aria-components";
import { Link } from "react-router";
import { navBadges } from "@/components/features/navigation/nav-items";
import { mensagensApi, mensagensKeys, type Notificacao } from "@/lib/api/mensagens";
import { useAuth } from "@/lib/auth";
import { cx } from "@/utils/cx";

const POLL_MS = 30_000;
const NO_POPOVER = 8;

/** Ícone por severidade — o mesmo mapa da página /notificacoes. */
export function SeverityIcon({ severidade, className }: { severidade: Notificacao["severidade"]; className?: string }) {
    const Icone = severidade === "Critical" ? AlertCircle : severidade === "Warning" ? AlertTriangle : Bell01;
    const cor = severidade === "Critical" ? "text-fg-error-primary" : severidade === "Warning" ? "text-fg-warning-primary" : "text-fg-quaternary";
    return <Icone className={cx("size-4 shrink-0", cor, className)} />;
}

export function tempoRelativo(iso: string): string {
    const minutos = Math.round((Date.now() - new Date(iso).getTime()) / 60_000);
    if (minutos < 1) return "agora";
    if (minutos < 60) return `${minutos} min`;
    const horas = Math.round(minutos / 60);
    if (horas < 24) return `${horas} h`;
    const dias = Math.round(horas / 24);
    return dias === 1 ? "ontem" : `${dias} dias`;
}

/** Só o contador: usado pelo sino e por quem quiser o badge. */
export function useUnreadCount() {
    const { tenant, isAuthenticated } = useAuth();
    const tenantId = tenant?.id ?? null;

    const query = useQuery({
        queryKey: mensagensKeys.contador(tenantId),
        queryFn: () => mensagensApi.contador(),
        enabled: isAuthenticated && !!tenantId,
        refetchInterval: POLL_MS,
        // Sem spinner: o badge só aparece quando há número.
        staleTime: POLL_MS / 2,
    });

    const naoLidas = query.data?.naoLidas ?? 0;

    // A casca (sidebar/MoreSheet/barra inferior) lê daqui, sem importar este módulo.
    useEffect(() => {
        navBadges.set("notificacoes", naoLidas);
    }, [naoLidas]);

    return { naoLidas, isLoading: query.isLoading };
}

export interface NotificationBellProps {
    /** "header" (padrão) ou "compact" para a sidebar. */
    variant?: "header" | "compact";
    className?: string;
}

export function NotificationBell({ variant = "header", className }: NotificationBellProps) {
    const { tenant } = useAuth();
    const tenantId = tenant?.id ?? null;
    const queryClient = useQueryClient();
    const { naoLidas } = useUnreadCount();
    const [aberto, setAberto] = useState(false);

    const lista = useQuery({
        queryKey: mensagensKeys.notificacoes(tenantId, { page: 1 }),
        queryFn: () => mensagensApi.notificacoes({ page: 1, pageSize: NO_POPOVER }),
        enabled: aberto && !!tenantId,
    });

    const marcarLida = async (n: Notificacao) => {
        if (n.lidaEm) return;
        await mensagensApi.marcarLida(n.id);
        queryClient.invalidateQueries({ queryKey: ["notificacoes", tenantId] });
    };

    const marcarTodas = async () => {
        await mensagensApi.marcarTodasLidas();
        queryClient.invalidateQueries({ queryKey: ["notificacoes", tenantId] });
    };

    return (
        <AriaDialogTrigger isOpen={aberto} onOpenChange={setAberto}>
            <AriaButton
                aria-label={naoLidas > 0 ? `Notificações (${naoLidas} não lidas)` : "Notificações"}
                className={cx(
                    "relative flex size-11 items-center justify-center rounded-lg text-fg-quaternary outline-focus-ring transition",
                    "hover:bg-primary_hover hover:text-fg-quaternary_hover focus-visible:outline-2",
                    variant === "compact" && "size-10",
                    className,
                )}
            >
                <Bell01 className="size-6" />
                {naoLidas > 0 && (
                    <span
                        aria-hidden="true"
                        className="absolute top-1.5 right-1.5 flex min-w-4 items-center justify-center rounded-full bg-error-solid px-1 text-[10px] font-semibold text-white tabular-nums"
                    >
                        {naoLidas > 9 ? "9+" : naoLidas}
                    </span>
                )}
            </AriaButton>

            <AriaPopover
                placement="bottom end"
                offset={8}
                className="w-[min(22rem,calc(100vw-2rem))] origin-top-right rounded-xl bg-primary shadow-lg ring-1 ring-secondary outline-hidden ring-inset duration-150 ease-out entering:animate-in entering:fade-in entering:zoom-in-95"
            >
                <AriaDialog aria-label="Notificações" className="flex max-h-[70dvh] flex-col outline-hidden">
                    <header className="flex items-center justify-between gap-2 border-b border-secondary px-4 py-3">
                        <h2 className="text-sm font-semibold text-primary">Notificações</h2>
                        {naoLidas > 0 && (
                            <button
                                type="button"
                                onClick={marcarTodas}
                                className="flex min-h-9 items-center gap-1 text-xs font-medium text-brand-secondary outline-focus-ring hover:underline focus-visible:outline-2"
                            >
                                <CheckDone01 className="size-4" />
                                Marcar todas
                            </button>
                        )}
                    </header>

                    <div className="min-h-0 flex-1 overflow-y-auto">
                        {lista.isLoading && <p className="px-4 py-6 text-center text-sm text-tertiary">Carregando…</p>}
                        {lista.isError && <p className="px-4 py-6 text-center text-sm text-tertiary">Não deu para carregar agora.</p>}
                        {lista.data?.items.length === 0 && (
                            <p className="px-4 py-8 text-center text-sm text-tertiary">Nada novo por aqui.</p>
                        )}
                        <ul className="divide-y divide-secondary">
                            {lista.data?.items.map((n) => (
                                <li key={n.id}>
                                    <Link
                                        to={n.link}
                                        onClick={() => {
                                            void marcarLida(n);
                                            setAberto(false);
                                        }}
                                        className={cx(
                                            "flex min-h-11 gap-3 px-4 py-3 outline-focus-ring hover:bg-primary_hover focus-visible:outline-2 focus-visible:-outline-offset-2",
                                            !n.lidaEm && "bg-brand-primary/40",
                                        )}
                                    >
                                        <SeverityIcon severidade={n.severidade} className="mt-0.5" />
                                        <div className="min-w-0 flex-1">
                                            <p className={cx("truncate text-sm text-primary", !n.lidaEm && "font-semibold")}>{n.titulo}</p>
                                            <p className="line-clamp-2 text-xs text-tertiary">{n.corpo}</p>
                                        </div>
                                        <span className="shrink-0 text-xs text-tertiary">{tempoRelativo(n.criadaEm)}</span>
                                    </Link>
                                </li>
                            ))}
                        </ul>
                    </div>

                    <footer className="border-t border-secondary px-4 py-2.5">
                        <Link
                            to="/notificacoes"
                            onClick={() => setAberto(false)}
                            className="flex min-h-9 items-center justify-center text-sm font-medium text-brand-secondary outline-focus-ring hover:underline focus-visible:outline-2"
                        >
                            Ver todas
                        </Link>
                    </footer>
                </AriaDialog>
            </AriaPopover>
        </AriaDialogTrigger>
    );
}
