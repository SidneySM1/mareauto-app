// Header do celular (TELAS §1.2): 56 px com [menu ☰] [logo] [lupa] [+ → /os/nova], alvos de 44 px.
import { Menu01, Plus, SearchLg } from "@untitledui/icons";
import { Link } from "react-router";
import { NotificationBell } from "@/components/features/mensagens/notification-bell";
import { BrandLogo } from "@/components/features/navigation/app-sidebar";
import { NOVA_ENTRADA_HREF } from "@/components/features/navigation/nav-items";
import { cx } from "@/utils/cx";

export interface MobileHeaderProps {
    onOpenMenu: () => void;
    onOpenSearch: () => void;
    /** Mostra o "+" (`os.criar`). */
    canCreate: boolean;
    className?: string;
}

const ICON_BUTTON =
    "flex size-11 items-center justify-center rounded-lg text-fg-quaternary outline-focus-ring transition hover:bg-primary_hover hover:text-fg-quaternary_hover focus-visible:outline-2";

export function MobileHeader({ onOpenMenu, onOpenSearch, canCreate, className }: MobileHeaderProps) {
    return (
        <header className={cx("sticky top-0 z-30 flex h-14 items-center gap-1 border-b border-secondary bg-primary px-2 lg:hidden", className)}>
            <button type="button" aria-label="Abrir menu" onClick={onOpenMenu} className={ICON_BUTTON}>
                <Menu01 className="size-6" />
            </button>
            <Link to="/" aria-label="Início" className="flex min-w-0 flex-1 items-center">
                <BrandLogo />
            </Link>
            <NotificationBell />
            <button type="button" aria-label="Buscar" onClick={onOpenSearch} className={ICON_BUTTON}>
                <SearchLg className="size-6" />
            </button>
            {canCreate && (
                <Link to={NOVA_ENTRADA_HREF} aria-label="Nova entrada" className={cx(ICON_BUTTON, "text-fg-brand-primary")}>
                    <Plus className="size-6" />
                </Link>
            )}
        </header>
    );
}
