import type { ToasterProps } from "sonner";
import { Toaster as SonnerToaster, useSonner } from "sonner";
import { cx } from "@/utils/cx";

export const DEFAULT_TOAST_POSITION = "top-right";

export const ToastsOverlay = () => {
    const { toasts } = useSonner();

    const styles = {
        "top-right": {
            className: "top-0 right-0",
            background: "linear-gradient(215deg, rgba(0, 0, 0, 0.10) 0%, rgba(0, 0, 0, 0.00) 50%)",
        },
        "top-left": {
            className: "top-0 left-0",
            background: "linear-gradient(139deg, rgba(0, 0, 0, 0.10) 0%, rgba(0, 0, 0, 0.00) 40.64%)",
        },
        "bottom-right": {
            className: "bottom-0 right-0",
            background: "linear-gradient(148deg, rgba(0, 0, 0, 0.00) 58.58%, rgba(0, 0, 0, 0.10) 97.86%)",
        },
        "bottom-left": {
            className: "bottom-0 left-0",
            background: "linear-gradient(214deg, rgba(0, 0, 0, 0.00) 54.54%, rgba(0, 0, 0, 0.10) 95.71%)",
        },
    };

    // Deduplicated list of positions
    const positions = toasts.reduce<NonNullable<ToasterProps["position"]>[]>((acc, t) => {
        acc.push(t.position || DEFAULT_TOAST_POSITION);
        return acc;
    }, []);

    return (
        <>
            {Object.entries(styles).map(([position, style]) => (
                <div
                    key={position}
                    className={cx(
                        "pointer-events-none fixed z-40 hidden h-72.5 w-130 transition duration-500 xs:block",
                        style.className,
                        positions.includes(position as keyof typeof styles) ? "visible opacity-100" : "invisible opacity-0",
                    )}
                    style={{
                        background: style.background,
                    }}
                />
            ))}
            <div
                className={cx(
                    "pointer-events-none fixed right-0 bottom-0 left-0 z-40 h-67.5 w-full bg-linear-to-t from-black/10 to-transparent transition duration-500 xs:hidden",
                    positions.length > 0 ? "visible opacity-100" : "invisible opacity-0",
                )}
            />
        </>
    );
};

export const Toaster = () => (
    <>
        <SonnerToaster
            position={DEFAULT_TOAST_POSITION}
            // Canto superior direito, afastados da borda para não ficarem colados no canto da tela.
            offset={{ top: 20, right: 20 }}
            mobileOffset={{ top: 12, right: 12, left: 12 }}
            // z-index MÁXIMO (> 999999999 default do sonner) + pointer-events
            // próprios nos toasts: o overlay dos slideouts (react-aria) é portado
            // pro fim do <body>, e sem isso o clique no X do toast acabava caindo
            // no X do slideout logo atrás. Agora o toast fica sempre por cima E
            // recebe o próprio clique.
            toastOptions={{ className: "pointer-events-auto" }}
            style={
                {
                    "--width": "400px",
                    zIndex: 2147483647,
                } as React.CSSProperties
            }
        />
        <ToastsOverlay />
    </>
);
