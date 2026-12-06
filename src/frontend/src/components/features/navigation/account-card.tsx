// Card do rodapé da sidebar (TELAS §1.1): avatar, nome, papel; abre um painel com tema (claro/escuro/sistema),
// Perfil e Sair. No celular vive dentro da gaveta e do MoreSheet.
import { ChevronSelectorVertical, LogOut01, Monitor01, Moon01, Sun, User01 } from "@untitledui/icons";
import {
    Button as AriaButton,
    Dialog as AriaDialog,
    DialogTrigger as AriaDialogTrigger,
    Link as AriaLink,
    Popover as AriaPopover,
    ToggleButton as AriaToggleButton,
    ToggleButtonGroup as AriaToggleButtonGroup,
} from "react-aria-components";
import { Avatar } from "@/components/base/avatar/avatar";
import type { MeUsuario, TenantResumo } from "@/lib/api/types";
import { roleLabel } from "@/lib/labels";
import { useTheme } from "@/providers/theme-provider";
import { cx } from "@/utils/cx";

/** "Sidney Mota" → "SM"; "João" → "J". */
export function nameInitials(name: string | null | undefined): string {
    const parts = (name ?? "").trim().split(/\s+/).filter(Boolean);
    if (parts.length === 0) return "";
    if (parts.length === 1) return parts[0][0].toUpperCase();
    return `${parts[0][0]}${parts[parts.length - 1][0]}`.toUpperCase();
}

const THEMES = [
    { id: "light", label: "Claro", icon: Sun },
    { id: "dark", label: "Escuro", icon: Moon01 },
    { id: "system", label: "Sistema", icon: Monitor01 },
] as const;

/** Seletor de tema segmentado (também usado na linha final do MoreSheet). */
export function ThemeSwitcher({ className }: { className?: string }) {
    const { theme, setTheme } = useTheme();
    return (
        <AriaToggleButtonGroup
            aria-label="Tema"
            selectionMode="single"
            disallowEmptySelection
            selectedKeys={[theme]}
            onSelectionChange={(keys) => {
                const key = [...keys][0];
                if (key) setTheme(key as "light" | "dark" | "system");
            }}
            className={cx("flex items-center gap-0.5 rounded-lg border border-secondary bg-secondary_alt p-0.5", className)}
        >
            {THEMES.map(({ id, label, icon: Icon }) => (
                <AriaToggleButton
                    key={id}
                    id={id}
                    aria-label={label}
                    className="flex h-9 flex-1 cursor-pointer items-center justify-center gap-1.5 rounded-md px-2 text-xs font-semibold text-quaternary outline-focus-ring transition hover:text-secondary focus-visible:outline-2 selected:bg-primary_alt selected:text-secondary selected:shadow-xs"
                >
                    <Icon className="size-4" />
                    <span className="hidden sm:inline">{label}</span>
                </AriaToggleButton>
            ))}
        </AriaToggleButtonGroup>
    );
}

interface AccountCardProps {
    user: MeUsuario | null;
    tenant: TenantResumo | null;
    onLogout: () => void;
    /** Onde o painel abre: à direita (sidebar fixa) ou acima (gaveta do celular). */
    placement?: "right" | "top";
    className?: string;
}

export function AccountCard({ user, tenant, onLogout, placement = "right", className }: AccountCardProps) {
    const name = user?.nome ?? "";
    const role = user ? roleLabel(user.papel) : "";

    return (
        <AriaDialogTrigger>
            <AriaButton
                aria-label={`Conta de ${name}. Tema, perfil e sair`}
                className={cx(
                    "flex w-full items-center gap-3 rounded-xl p-3 text-left ring-1 ring-secondary outline-focus-ring transition duration-100 ease-linear ring-inset hover:bg-primary_hover focus-visible:outline-2 focus-visible:outline-offset-2 pressed:bg-primary_hover",
                    className,
                )}
            >
                <Avatar size="md" src={user?.avatarUrl ?? undefined} alt="" initials={nameInitials(name)} className="shrink-0" />
                <span className="min-w-0 flex-1">
                    <span className="block truncate text-sm font-semibold text-primary">{name || "—"}</span>
                    <span className="block truncate text-sm text-tertiary">{[role, tenant?.nome].filter(Boolean).join(" · ")}</span>
                </span>
                <ChevronSelectorVertical className="size-4 shrink-0 text-fg-quaternary" aria-hidden="true" />
            </AriaButton>

            <AriaPopover placement={placement === "right" ? "right bottom" : "top"} offset={8} className="w-72 duration-150 animate-in fade-in zoom-in-95">
                <AriaDialog aria-label="Conta" className="flex flex-col gap-3 rounded-xl bg-primary p-3 shadow-lg ring-1 ring-secondary_alt outline-hidden">
                    <div className="flex items-center gap-3 px-1">
                        <Avatar size="md" src={user?.avatarUrl ?? undefined} alt="" initials={nameInitials(name)} />
                        <div className="min-w-0">
                            <p className="truncate text-sm font-semibold text-primary">{name}</p>
                            <p className="truncate text-xs text-tertiary">{[role, user?.email].filter(Boolean).join(" · ")}</p>
                        </div>
                    </div>
                    <div className="flex flex-col gap-1.5 px-1">
                        <p className="text-xs font-medium text-tertiary">Tema</p>
                        <ThemeSwitcher />
                    </div>
                    <div className="flex flex-col gap-0.5 border-t border-secondary pt-2">
                        <AriaLink
                            href="/perfil"
                            className="flex min-h-11 items-center gap-2 rounded-lg px-2 text-sm font-medium text-secondary outline-focus-ring hover:bg-primary_hover focus-visible:outline-2"
                        >
                            <User01 className="size-4 text-fg-quaternary" /> Perfil
                        </AriaLink>
                        <button
                            type="button"
                            onClick={onLogout}
                            className="flex min-h-11 items-center gap-2 rounded-lg px-2 text-left text-sm font-medium text-secondary outline-focus-ring hover:bg-primary_hover focus-visible:outline-2"
                        >
                            <LogOut01 className="size-4 text-fg-quaternary" /> Sair
                        </button>
                    </div>
                </AriaDialog>
            </AriaPopover>
        </AriaDialogTrigger>
    );
}
