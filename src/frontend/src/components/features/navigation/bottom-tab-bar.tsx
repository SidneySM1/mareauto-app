// Barra inferior do celular (TELAS §1.2, UX-01): 5 itens — Início · OS (Mecânico/Auxiliar: Pátio) · central
// elevado (Radar; some com RadarEnabled=false ou sem radar.ver → Nova entrada; Finance → Financeiro; Stock →
// Estoque) · Agenda (Finance → Relatórios; Stock → Catálogo) · Mais. Oculta em /radar, /os/nova, /os/:id/checkin,
// /os/:id/entrega, /p/* e enquanto houver modal/sheet aberto.
import { type FC, useEffect, useMemo, useState } from "react";
import {
    BankNote01,
    BarChart01,
    Bell01,
    Calendar,
    ClipboardCheck,
    DotsHorizontal,
    HomeLine,
    Package,
    Plus,
    Tag01,
    Target04,
    Tool02,
    Users01,
} from "@untitledui/icons";
import { Link, matchPath, useLocation } from "react-router";
import { NOVA_ENTRADA_HREF, isNavItemActive } from "@/components/features/navigation/nav-items";
import { useAuth } from "@/lib/auth";
import { useSettings } from "@/lib/settings";
import { cx } from "@/utils/cx";

export interface TabItem {
    key: string;
    label: string;
    href: string;
    icon: FC<{ className?: string }>;
}

/** Rotas de tela cheia: sem header nem barra inferior no celular. */
export const FULLSCREEN_ROUTE_PATTERNS = ["/radar", "/os/nova", "/os/:id/checkin", "/os/:id/entrega", "/os/:id/imprimir", "/p/*"];

export function isFullscreenRoute(pathname: string): boolean {
    return FULLSCREEN_ROUTE_PATTERNS.some((pattern) => matchPath({ path: pattern, end: true }, pathname));
}

/** true enquanto existe algum diálogo do react-aria aberto (modal, drawer, sheet, paleta). */
export function useDialogOpen(): boolean {
    const [open, setOpen] = useState(false);
    useEffect(() => {
        const check = () => setOpen(!!document.querySelector('[data-rac][role="dialog"], [data-rac][role="alertdialog"]'));
        check();
        const observer = new MutationObserver(check);
        observer.observe(document.body, { childList: true, subtree: true });
        return () => observer.disconnect();
    }, []);
    return open;
}

/** Monta os 4 itens de rota da barra conforme papel, permissões e flags (o 5º é "Mais"). */
export function useBottomTabItems(): { left: TabItem[]; central: TabItem; right: TabItem[] } {
    const { role, can } = useAuth();
    const { isModuleEnabled } = useSettings();

    return useMemo(() => {
        const isMechanic = role === "Mechanic" || role === "MechanicAssistant";

        const inicio: TabItem = { key: "inicio", label: "Início", href: "/", icon: HomeLine };
        const osTab: TabItem = isMechanic
            ? { key: "patio", label: "Pátio", href: "/patio", icon: Tool02 }
            : { key: "os", label: "OS", href: "/os", icon: ClipboardCheck };

        let central: TabItem;
        if (isModuleEnabled("radar") && can("radar.ver")) central = { key: "radar", label: "Radar", href: "/radar", icon: Target04 };
        else if (role === "Finance" && isModuleEnabled("financeiro") && can("financeiro.ver"))
            central = { key: "financeiro", label: "Financeiro", href: "/financeiro", icon: BankNote01 };
        else if (role === "Stock" && isModuleEnabled("estoque") && can("estoque.ver"))
            central = { key: "estoque", label: "Estoque", href: "/estoque", icon: Package };
        else if (can("os.criar")) central = { key: "nova-entrada", label: "Nova entrada", href: NOVA_ENTRADA_HREF, icon: Plus };
        // Papéis sem Radar, sem módulo próprio e sem os.criar (Finance/Stock com módulos desligados): o sino
        else central = { key: "notificacoes", label: "Notificações", href: "/notificacoes", icon: Bell01 };

        let fourth: TabItem;
        if (can("agenda.ver")) fourth = { key: "agenda", label: "Agenda", href: "/agenda", icon: Calendar };
        else if (role === "Finance") fourth = { key: "relatorios", label: "Relatórios", href: "/relatorios", icon: BarChart01 };
        else if (role === "Stock") fourth = { key: "catalogo", label: "Catálogo", href: "/catalogo", icon: Tag01 };
        else fourth = { key: "clientes", label: "Clientes", href: "/clientes", icon: Users01 };

        return { left: [inicio, osTab], central, right: [fourth] };
    }, [role, can, isModuleEnabled]);
}

export interface BottomTabBarProps {
    onOpenMore: () => void;
    /** Não lidas (badge no "Mais"). */
    moreBadge?: number;
    /** Força esconder (além das regras de rota/diálogo). */
    hidden?: boolean;
    className?: string;
}

export function BottomTabBar({ onOpenMore, moreBadge = 0, hidden, className }: BottomTabBarProps) {
    const { pathname } = useLocation();
    const dialogOpen = useDialogOpen();
    const { left, central, right } = useBottomTabItems();

    if (hidden || dialogOpen || isFullscreenRoute(pathname)) return null;

    const tab = (item: TabItem) => {
        const active = isNavItemActive(item.href, pathname);
        return (
            <Link
                key={item.key}
                to={item.href}
                aria-current={active ? "page" : undefined}
                className={cx(
                    "relative flex min-h-11 flex-col items-center justify-center gap-0.5 rounded-lg text-[11px] font-medium outline-focus-ring focus-visible:outline-2",
                    active ? "text-brand-secondary" : "text-quaternary",
                )}
            >
                {active && <span className="absolute top-0 h-0.5 w-8 rounded-full bg-brand-solid" aria-hidden="true" />}
                <item.icon className="size-6" />
                <span className="truncate">{item.label}</span>
            </Link>
        );
    };

    const centralActive = isNavItemActive(central.href, pathname);

    return (
        <nav aria-label="Navegação principal" className={cx("fixed inset-x-0 bottom-0 z-30 border-t border-secondary bg-primary pb-safe lg:hidden", className)}>
            <div className="grid h-16 grid-cols-5 items-stretch px-1">
                {left.map(tab)}
                <div className="relative flex items-end justify-center">
                    <Link
                        to={central.href}
                        aria-label={central.label}
                        aria-current={centralActive ? "page" : undefined}
                        className={cx(
                            "absolute -top-3 flex size-14 flex-col items-center justify-center rounded-full text-white shadow-lg ring-4 ring-primary outline-focus-ring transition focus-visible:outline-2 focus-visible:outline-offset-2",
                            // O botão central é o lugar mais valioso da tela no celular. Quando ele é
                            // o Radar, ganha o degradê e o brilho da feature; nos outros papéis
                            // (Financeiro, Estoque, Nova entrada) segue sólido na cor da marca, para
                            // o degradê continuar querendo dizer "Radar" e não "botão central".
                            central.key === "radar"
                                ? "bg-radar glow-radar"
                                : "bg-brand-solid hover:bg-brand-solid_hover",
                            centralActive && central.key !== "radar" && "ring-brand-200 dark:ring-brand-600/40",
                        )}
                    >
                        <central.icon className="size-7" />
                    </Link>
                    <span className="mb-1.5 text-[11px] font-medium text-quaternary">{central.label}</span>
                </div>
                {right.map(tab)}
                <button
                    type="button"
                    onClick={onOpenMore}
                    className="relative flex min-h-11 flex-col items-center justify-center gap-0.5 rounded-lg text-[11px] font-medium text-quaternary outline-focus-ring focus-visible:outline-2"
                >
                    <DotsHorizontal className="size-6" />
                    <span>Mais</span>
                    {moreBadge > 0 && (
                        <span
                            className="absolute top-1.5 right-[22%] flex h-4 min-w-4 items-center justify-center rounded-full bg-error-solid px-1 text-[10px] font-semibold text-white"
                            aria-label={`${moreBadge} não lidas`}
                        >
                            {moreBadge > 99 ? "99+" : moreBadge}
                        </span>
                    )}
                </button>
            </div>
        </nav>
    );
}
