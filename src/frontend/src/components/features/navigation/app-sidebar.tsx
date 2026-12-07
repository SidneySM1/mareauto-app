// Sidebar fixa de 280 px (≥ lg) e a mesma lista na gaveta do celular (TELAS §1.1/§1.2): logo → busca (abre a
// CommandPalette, mostra Ctrl K) → botão Nova entrada → grupos de itens → AccountCard. O destaque do item ativo vem
// do CSS `.app-sidebar` em globals.css. Itens já chegam filtrados por permissão/flag (filterNavItems).
import { Fragment, useCallback, useEffect, useState } from "react";
import { Plus, SearchLg, XClose } from "@untitledui/icons";
import { Dialog as AriaDialog, Modal as AriaModal, ModalOverlay as AriaModalOverlay } from "react-aria-components";
import { NavItemBase } from "@/components/application/app-navigation/base-components/nav-item";
import { Button } from "@/components/base/buttons/button";
import { NotificationBell } from "@/components/features/mensagens/notification-bell";
import { AccountCard } from "@/components/features/navigation/account-card";
import { NOVA_ENTRADA_HREF, type NavBadgeKey, type NavItem, groupNavItems, isNavItemActive } from "@/components/features/navigation/nav-items";
import type { MeUsuario, TenantResumo } from "@/lib/api/types";
import { cx } from "@/utils/cx";

/** Atalho da busca: ⌘K no Mac, Ctrl K no resto. */
const IS_MAC = typeof navigator !== "undefined" && /mac|iphone|ipad/i.test(navigator.userAgent);
export const SEARCH_SHORTCUT = IS_MAC ? "⌘K" : "Ctrl K";

export function BrandLogo({ className }: { className?: string }) {
    return (
        <span className={cx("flex h-8 items-center", className)}>
            <img src="/brand/logo.svg" alt="Maré Auto" className="h-7 w-auto dark:hidden" />
            <img src="/brand/logo-escuro.svg" alt="Maré Auto" className="hidden h-7 w-auto dark:block" />
        </span>
    );
}

export interface AppSidebarProps {
    items: NavItem[];
    activeUrl: string;
    badges?: Partial<Record<NavBadgeKey, number>>;
    onOpenSearch: () => void;
    /** Mostra o botão Nova entrada (`os.criar`). */
    canCreate: boolean;
    user: MeUsuario | null;
    tenant: TenantResumo | null;
    onLogout: () => void;
}

export function SidebarContent({
    items,
    activeUrl,
    badges,
    onOpenSearch,
    canCreate,
    user,
    tenant,
    onLogout,
    inDrawer,
}: AppSidebarProps & { inDrawer?: boolean }) {
    const groups = groupNavItems(items.filter((item) => !item.hideInSidebar));

    return (
        <>
            {/* O sino fica ao lado da logo: além de abrir as notificações, é ele que mantém o contador
                de não lidas publicado em `navBadges`, de onde o item "Notificações" tira o selo. */}
            <div className="flex items-center justify-between gap-2 px-1">
                <BrandLogo />
                <NotificationBell variant="compact" />
            </div>

            <button
                type="button"
                onClick={onOpenSearch}
                aria-label="Buscar (Ctrl K)"
                className="mt-5 flex h-10 w-full items-center gap-2 rounded-lg bg-primary px-3 text-left text-sm text-placeholder shadow-xs ring-1 ring-primary outline-focus-ring transition ring-inset hover:bg-primary_hover focus-visible:outline-2"
            >
                <SearchLg className="size-4 shrink-0 text-fg-quaternary" aria-hidden="true" />
                <span className="flex-1 truncate">Buscar</span>
                <kbd className="rounded px-1 py-0.5 text-xs font-medium text-quaternary ring-1 ring-secondary">{SEARCH_SHORTCUT}</kbd>
            </button>

            {canCreate && (
                <Button href={NOVA_ENTRADA_HREF} size="lg" iconLeading={Plus} className="mt-3 min-h-11 w-full">
                    Nova entrada
                </Button>
            )}

            <nav aria-label="Principal" className="mt-5 flex min-h-0 flex-1 flex-col gap-5 overflow-y-auto">
                {groups.map((group) => (
                    <div key={group.group} className="flex flex-col gap-0.5">
                        <p className="px-2 pb-1 text-xs font-semibold tracking-wide text-quaternary uppercase">{group.label}</p>
                        {group.items.map((item) => {
                            const badge = item.badge ? badges?.[item.badge] : undefined;
                            const link = (
                                <NavItemBase
                                    type="link"
                                    href={item.href}
                                    icon={item.icon}
                                    badge={badge && badge > 0 ? badge : undefined}
                                    current={isNavItemActive(item.href, activeUrl)}
                                >
                                    {item.label}
                                </NavItemBase>
                            );
                            // O destaque é por CSS num invólucro (`.nav-destaque` em globals.css) em
                            // vez de prop nova no NavItemBase: aquele componente é base do Untitled
                            // UI, usado por todo o menu, e mexer nele para atender uma tela só é
                            // trocar um problema local por um global.
                            return item.destaque ? (
                                <div key={item.key} className="nav-destaque rounded-md">
                                    {link}
                                </div>
                            ) : (
                                <Fragment key={item.key}>{link}</Fragment>
                            );
                        })}
                    </div>
                ))}
            </nav>

            <div className="mt-auto pt-4">
                <AccountCard user={user} tenant={tenant} onLogout={onLogout} placement={inDrawer ? "top" : "right"} />
            </div>
        </>
    );
}

/** Sidebar fixa do desktop. */
export function AppSidebar(props: AppSidebarProps) {
    return (
        <aside className="app-sidebar sticky top-0 z-30 hidden h-dvh w-[280px] shrink-0 flex-col border-r border-secondary bg-primary px-4 pt-5 pb-4 lg:flex">
            <SidebarContent {...props} />
        </aside>
    );
}

/** Duração da saída da gaveta: igual à da entrada (duration-300). */
const MENU_EXIT_MS = 300;

interface MobileNavDrawerProps extends AppSidebarProps {
    open: boolean;
    onClose: () => void;
}

/** Gaveta do celular com a mesma sidebar (abre pelo ☰ do MobileHeader). Fecha ao trocar de rota. */
export function MobileNavDrawer({ open, onClose, ...props }: MobileNavDrawerProps) {
    const [closing, setClosing] = useState(false);

    // A saída é animada aqui, sem o estado "exiting" do react-aria (ver modals/modal.tsx)
    const closeMenu = useCallback(() => {
        setClosing(true);
        window.setTimeout(() => {
            setClosing(false);
            onClose();
        }, MENU_EXIT_MS);
    }, [onClose]);

    useEffect(() => {
        if (open) closeMenu();
        // eslint-disable-next-line react-hooks/exhaustive-deps -- só ao trocar de rota
    }, [props.activeUrl]);

    if (!open) return null;

    return (
        <AriaModalOverlay
            isOpen
            isDismissable
            onOpenChange={(isOpen) => !isOpen && closeMenu()}
            className={cx(
                "fixed inset-0 z-50 transition-colors duration-300 ease-out lg:hidden",
                closing ? "bg-transparent" : "bg-overlay/70 animate-in fade-in",
            )}
        >
            <AriaModal
                className={cx(
                    "h-dvh w-[300px] max-w-[85vw] outline-hidden",
                    closing ? "duration-300 ease-out animate-out fill-mode-forwards slide-out-to-left" : "duration-300 ease-out animate-in slide-in-from-left",
                )}
            >
                <AriaDialog aria-label="Menu" className="app-sidebar relative flex h-full flex-col bg-primary px-4 pt-5 pb-safe shadow-xl outline-hidden">
                    <button
                        type="button"
                        aria-label="Fechar menu"
                        onClick={closeMenu}
                        className="absolute top-3 -right-12 flex size-11 items-center justify-center rounded-lg text-white hover:bg-white/10"
                    >
                        <XClose className="size-5" />
                    </button>
                    <div className="flex min-h-0 flex-1 flex-col pb-4">
                        <SidebarContent {...props} inDrawer />
                    </div>
                </AriaDialog>
            </AriaModal>
        </AriaModalOverlay>
    );
}
