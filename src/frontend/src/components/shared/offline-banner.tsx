// Aviso de rede (TELAS §0): aparece quando o navegador fica offline e some ao voltar. Não bloqueia nada —
// as telas mantêm o cache do TanStack Query e as ações otimistas fazem rollback se falharem.
import { useEffect, useState } from "react";
import { WifiOff } from "@untitledui/icons";
import { cx } from "@/utils/cx";

export function useOnline(): boolean {
    const [online, setOnline] = useState(() => (typeof navigator === "undefined" ? true : navigator.onLine));
    useEffect(() => {
        const up = () => setOnline(true);
        const down = () => setOnline(false);
        window.addEventListener("online", up);
        window.addEventListener("offline", down);
        return () => {
            window.removeEventListener("online", up);
            window.removeEventListener("offline", down);
        };
    }, []);
    return online;
}

export function OfflineBanner({ className }: { className?: string }) {
    const online = useOnline();
    if (online) return null;
    return (
        <div
            role="status"
            aria-live="polite"
            className={cx("flex items-center justify-center gap-2 bg-warning-primary px-4 py-2 text-sm font-medium text-warning-primary", className)}
        >
            <WifiOff className="size-4 shrink-0" aria-hidden="true" />
            Você está offline. O que já carregou continua disponível; novas alterações serão enviadas quando a conexão voltar.
        </div>
    );
}
