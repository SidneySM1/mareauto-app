// Casca do app (TELAS §0, §1): guarda de sessão → SettingsProvider → sidebar fixa (≥ lg) ou header + gaveta +
// BottomTabBar + MoreSheet (< lg); CommandPalette com Ctrl/⌘ K; OfflineBanner; atalhos globais (N nova entrada,
// ? legenda). O acesso por rota (permissão/flag) é feito pelo RoleGate em volta de cada elemento no main.tsx.
import { useEffect, useMemo, useState } from "react";
import { Navigate, Outlet, useLocation, useNavigate } from "react-router";
import { AppSidebar, MobileNavDrawer } from "@/components/features/navigation/app-sidebar";
import { BottomTabBar, isFullscreenRoute } from "@/components/features/navigation/bottom-tab-bar";
import { MobileHeader } from "@/components/features/navigation/mobile-header";
import { MoreSheet } from "@/components/features/navigation/more-sheet";
import { BASE_NAV_ITEMS, NOVA_ENTRADA_HREF, type NavItem, filterNavItems, mergeNavItems, useNavBadges } from "@/components/features/navigation/nav-items";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { CommandPalette, commandPalette } from "@/components/shared/command-palette";
import { OfflineBanner } from "@/components/shared/offline-banner";
import { useAuth } from "@/lib/auth";
import { aplicarMetadados } from "@/lib/metadados";
import { SettingsProvider, useSettings } from "@/lib/settings";
import { agendaNavItems } from "@/pages/agenda/routes";
import { auditoriaNavItems } from "@/pages/auditoria/routes";
import { catalogoNavItems } from "@/pages/catalogo/routes";
import { clientesNavItems } from "@/pages/clientes/routes";
import { configuracoesNavItems } from "@/pages/configuracoes/routes";
import { equipeNavItems } from "@/pages/equipe/routes";
import { estoqueNavItems } from "@/pages/estoque/routes";
import { financeiroNavItems } from "@/pages/financeiro/routes";
import { garantiaNavItems } from "@/pages/garantias/routes";
import { integracoesNavItems } from "@/pages/integracoes/routes";
import { lembretesNavItems } from "@/pages/lembretes/routes";
import { manutencaoNavItems } from "@/pages/manutencao/routes";
import { mensagensNavItems } from "@/pages/mensagens/routes";
import { osNavItems } from "@/pages/os/routes";
import { execucaoNavItems } from "@/pages/patio/routes";
import { pesquisaNavItems } from "@/pages/pesquisas/routes";
import { radarNavItems } from "@/pages/radar/routes";
import { tecnicoNavItems } from "@/pages/tecnico/routes";
import { relatoriosNavItems } from "@/pages/relatorios/routes";
import { veiculosNavItems } from "@/pages/veiculos/routes";
import { cx } from "@/utils/cx";

// MÓDULOS: o integrador passa aqui os `<modulo>NavItems` exportados por cada `pages/<modulo>/routes.tsx`
// (ex.: `mergeNavItems(BASE_NAV_ITEMS, clientesNavItems, osNavItems)`). Mesma `key` substitui o item base.
const NAV_ITEMS: NavItem[] = mergeNavItems(
    BASE_NAV_ITEMS,
    clientesNavItems,
    veiculosNavItems,
    catalogoNavItems,
    equipeNavItems,
    mensagensNavItems,
    integracoesNavItems,
    auditoriaNavItems,
    manutencaoNavItems,
    osNavItems,
    agendaNavItems,
    pesquisaNavItems,
    // Onda 2b. O `orcamento` não entra: ele vive dentro da OS e não tem item de menu.
    execucaoNavItems,
    garantiaNavItems,
    financeiroNavItems,
    lembretesNavItems,
    configuracoesNavItems,
    relatoriosNavItems,
    estoqueNavItems,
    radarNavItems,
    // Biblioteca técnica (só link): item de "cadastros", porque é acervo da oficina.
    tecnicoNavItems,
);

/**
 * Item de navegação que corresponde à rota atual, do mais específico para o mais genérico:
 * `/os/nova` tem de ganhar de `/os`, senão toda tela da OS herdaria o título da lista.
 */
function itemDaRota(items: NavItem[], pathname: string): NavItem | undefined {
    const candidatos = items.filter((i) => pathname === i.href || pathname.startsWith(`${i.href}/`));
    return candidatos.sort((a, b) => b.href.length - a.href.length)[0];
}

/** Teclas de atalho não valem dentro de campos de texto nem com modificadores. */
function isTypingTarget(target: EventTarget | null) {
    const el = target as HTMLElement | null;
    if (!el) return false;
    const tag = el.tagName;
    return tag === "INPUT" || tag === "TEXTAREA" || tag === "SELECT" || el.isContentEditable;
}

const SHORTCUTS: { keys: string; label: string }[] = [
    { keys: "Ctrl K", label: "Busca global" },
    { keys: "N", label: "Nova entrada" },
    { keys: "?", label: "Esta legenda" },
    { keys: "Esc", label: "Fecha o que estiver aberto" },
];

function Shell() {
    const location = useLocation();
    const navigate = useNavigate();
    const { user, tenant, role, can, logout } = useAuth();
    const { isModuleEnabled } = useSettings();
    const badges = useNavBadges();
    const [menuOpen, setMenuOpen] = useState(false);
    const [moreOpen, setMoreOpen] = useState(false);
    const [shortcutsOpen, setShortcutsOpen] = useState(false);

    const canCreate = can("os.criar");
    const items = useMemo(() => filterNavItems(NAV_ITEMS, { role, can, isModuleEnabled }), [role, can, isModuleEnabled]);
    const fullscreen = isFullscreenRoute(location.pathname);

    // Título da aba por tela. A recepção trabalha com cinco abas abertas (OS, pátio, agenda,
    // cliente, orçamento) e, com todas escritas "Maré Auto", a única forma de achar a certa é
    // clicando uma por uma. O rótulo sai do item de navegação — a mesma palavra do menu, para a aba
    // e o menu nunca divergirem. Telas de detalhe (uma OS, um cliente) podem sobrepor chamando
    // `aplicarMetadados` com o número da OS; este é o piso, não o teto.
    useEffect(() => {
        const atual = itemDaRota(items, location.pathname);
        return aplicarMetadados({ titulo: atual?.label ?? null });
    }, [items, location.pathname]);

    // Atalhos globais (TELAS §0): Ctrl/⌘ K busca · N nova entrada · ? legenda
    useEffect(() => {
        function onKeyDown(event: KeyboardEvent) {
            if ((event.ctrlKey || event.metaKey) && !event.altKey && !event.shiftKey && event.key.toLowerCase() === "k") {
                event.preventDefault(); // Ctrl K abre a busca do navegador no Chrome e no Firefox
                commandPalette.toggle();
                return;
            }
            if (event.ctrlKey || event.metaKey || event.altKey || isTypingTarget(event.target)) return;
            if (commandPalette.getState().open) return;
            if (event.key === "n" || event.key === "N") {
                if (canCreate && !fullscreen) {
                    event.preventDefault();
                    navigate(NOVA_ENTRADA_HREF);
                }
            } else if (event.key === "?") {
                event.preventDefault();
                setShortcutsOpen((open) => !open);
            }
        }
        document.addEventListener("keydown", onKeyDown);
        return () => document.removeEventListener("keydown", onKeyDown);
    }, [canCreate, fullscreen, navigate]);

    // Fecha sheets ao trocar de rota
    useEffect(() => {
        setMoreOpen(false);
        setShortcutsOpen(false);
    }, [location.pathname]);

    const openSearch = () => commandPalette.open();
    const sidebarProps = { items, activeUrl: location.pathname, badges, onOpenSearch: openSearch, canCreate, user, tenant, onLogout: logout };

    return (
        <div className="flex min-h-dvh flex-col bg-primary lg:flex-row">
            <AppSidebar {...sidebarProps} />

            <div className="flex min-h-dvh min-w-0 flex-1 flex-col">
                {!fullscreen && <MobileHeader onOpenMenu={() => setMenuOpen(true)} onOpenSearch={openSearch} canCreate={canCreate} />}
                <OfflineBanner />
                {/* Fundo com o degradê da marca no canto inferior esquerdo; pb-20 deixa espaço para a barra inferior */}
                <main className={cx("min-w-0 flex-1 bg-page", !fullscreen && "pb-20 lg:pb-0")}>
                    <Outlet />
                </main>
            </div>

            <BottomTabBar onOpenMore={() => setMoreOpen(true)} moreBadge={badges.notificacoes ?? 0} />
            <MoreSheet open={moreOpen} onClose={() => setMoreOpen(false)} items={items} badges={badges} user={user} onLogout={logout} />
            <MobileNavDrawer open={menuOpen} onClose={() => setMenuOpen(false)} {...sidebarProps} />
            <CommandPalette />

            <BottomSheet open={shortcutsOpen} onClose={() => setShortcutsOpen(false)} title="Atalhos do teclado" description="Valem fora dos campos de texto.">
                <ul className="flex flex-col divide-y divide-secondary pb-2">
                    {SHORTCUTS.map((shortcut) => (
                        <li key={shortcut.keys} className="flex items-center justify-between py-3 text-sm">
                            <span className="text-secondary">{shortcut.label}</span>
                            <kbd className="rounded-md bg-secondary px-2 py-1 text-xs font-semibold text-primary ring-1 ring-secondary">{shortcut.keys}</kbd>
                        </li>
                    ))}
                </ul>
            </BottomSheet>
        </div>
    );
}

/** Guarda de sessão: carregando → spinner; sem sessão → /login (guarda a rota para voltar depois). */
export default function AppLayout() {
    const location = useLocation();
    const { isAuthenticated, isLoading } = useAuth();

    if (isLoading) {
        return (
            <div className="flex min-h-dvh items-center justify-center bg-primary" role="status" aria-label="Carregando">
                <div className="size-8 animate-spin rounded-full border-2 border-brand-600 border-t-transparent motion-reduce:animate-none" />
            </div>
        );
    }
    if (!isAuthenticated) return <Navigate to="/login" replace state={{ from: `${location.pathname}${location.search}` }} />;

    return (
        <SettingsProvider>
            <Shell />
        </SettingsProvider>
    );
}
