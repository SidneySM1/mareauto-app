// "Mais" do celular (TELAS §1.2): BottomSheet com grade de 3 colunas (ícone 24 px + rótulo) com as telas que não
// estão na barra inferior, badge de não lidas em Notificações, e linha final com tema e Sair. Fecha ao escolher.
import { LogOut01 } from "@untitledui/icons";
import { Link } from "react-router";
import { Avatar } from "@/components/base/avatar/avatar";
import { ThemeSwitcher, nameInitials } from "@/components/features/navigation/account-card";
import type { NavBadgeKey, NavItem } from "@/components/features/navigation/nav-items";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import type { MeUsuario } from "@/lib/api/types";
import { roleLabel } from "@/lib/labels";

export interface MoreSheetProps {
    open: boolean;
    onClose: () => void;
    /** Itens já filtrados por permissão/flag; os com `hideInMoreSheet` são descartados aqui. */
    items: NavItem[];
    badges?: Partial<Record<NavBadgeKey, number>>;
    user: MeUsuario | null;
    onLogout: () => void;
}

export function MoreSheet({ open, onClose, items, badges, user, onLogout }: MoreSheetProps) {
    const visible = items.filter((item) => !item.hideInMoreSheet);

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            title="Mais"
            size="auto"
            footer={
                <div className="flex items-center justify-between gap-3">
                    <ThemeSwitcher className="flex-1" />
                    <button
                        type="button"
                        onClick={() => {
                            onClose();
                            onLogout();
                        }}
                        className="flex min-h-11 items-center gap-2 rounded-lg px-3 text-sm font-semibold text-secondary outline-focus-ring hover:bg-primary_hover focus-visible:outline-2"
                    >
                        <LogOut01 className="size-5 text-fg-quaternary" /> Sair
                    </button>
                </div>
            }
        >
            {user && (
                <div className="mb-3 flex items-center gap-3 rounded-xl bg-secondary p-3">
                    <Avatar size="md" src={user.avatarUrl ?? undefined} alt="" initials={nameInitials(user.nome)} />
                    <div className="min-w-0">
                        <p className="truncate text-sm font-semibold text-primary">{user.nome}</p>
                        <p className="truncate text-xs text-tertiary">{roleLabel(user.papel)}</p>
                    </div>
                </div>
            )}
            <ul className="grid grid-cols-3 gap-2 pb-2">
                {visible.map((item) => {
                    const badge = item.badge ? badges?.[item.badge] : undefined;
                    return (
                        <li key={item.key}>
                            <Link
                                to={item.href}
                                onClick={onClose}
                                className="relative flex min-h-[76px] flex-col items-center justify-center gap-1.5 rounded-xl bg-primary p-2 text-center ring-1 ring-secondary outline-focus-ring transition ring-inset hover:bg-primary_hover focus-visible:outline-2"
                            >
                                <item.icon className="size-6 text-fg-quaternary" />
                                <span className="text-xs font-medium text-secondary">{item.label}</span>
                                {badge && badge > 0 ? (
                                    <span className="absolute top-2 right-2 flex h-5 min-w-5 items-center justify-center rounded-full bg-error-solid px-1 text-[10px] font-semibold text-white">
                                        {badge > 99 ? "99+" : badge}
                                    </span>
                                ) : null}
                            </Link>
                        </li>
                    );
                })}
            </ul>
        </BottomSheet>
    );
}
