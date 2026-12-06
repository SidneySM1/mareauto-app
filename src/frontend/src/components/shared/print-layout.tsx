// Página de impressão (TELAS §3.10, OS-14): sem sidebar/barra, sempre clara (ignora dark mode), `@page` A4 e
// `@media print`. Usada por /os/:id/imprimir e /p/os/:token/imprimir. Botão "Imprimir / Salvar PDF" some no papel.
import { type ReactNode, useEffect } from "react";
import { Printer } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { cx } from "@/utils/cx";

export interface PrintOficina {
    nome: string;
    logoUrl?: string | null;
    telefone?: string | null;
    endereco?: string | null;
    cnpj?: string | null;
}

export interface PrintLayoutProps {
    title: string;
    subtitle?: string;
    oficina?: PrintOficina | null;
    /** Ações extras ao lado do botão de imprimir (ex.: "Voltar para a OS"). */
    actions?: ReactNode;
    /** Chama window.print() ao montar (quando aberto pelo link do WhatsApp com ?print=1). */
    autoPrint?: boolean;
    children: ReactNode;
    className?: string;
}

const PRINT_CSS = `
@page { size: A4; margin: 12mm; }
@media print {
  html, body { background: #fff !important; }
  .print-hidden { display: none !important; }
  .print-page { box-shadow: none !important; margin: 0 !important; max-width: none !important; padding: 0 !important; }
  .print-break-inside-avoid { break-inside: avoid; }
}
`;

export function PrintLayout({ title, subtitle, oficina, actions, autoPrint, children, className }: PrintLayoutProps) {
    // Sempre claro: tira o dark-mode enquanto a página de impressão está montada e devolve ao sair
    useEffect(() => {
        const root = document.documentElement;
        const hadDark = root.classList.contains("dark-mode");
        root.classList.remove("dark-mode");
        root.style.colorScheme = "light";
        const previousTitle = document.title;
        document.title = `${title} · Maré Auto`;
        return () => {
            if (hadDark) root.classList.add("dark-mode");
            root.style.colorScheme = "";
            document.title = previousTitle;
        };
    }, [title]);

    useEffect(() => {
        if (!autoPrint) return;
        const id = window.setTimeout(() => window.print(), 300);
        return () => window.clearTimeout(id);
    }, [autoPrint]);

    return (
        <div className={cx("min-h-dvh bg-secondary text-primary print:bg-primary", className)}>
            <style>{PRINT_CSS}</style>
            <div className="print-hidden sticky top-0 z-10 flex items-center justify-between gap-3 border-b border-secondary bg-primary px-4 py-3 lg:px-8">
                <p className="truncate text-sm font-semibold text-secondary">{title}</p>
                <div className="flex items-center gap-2">
                    {actions}
                    <Button size="md" iconLeading={Printer} onClick={() => window.print()} className="min-h-11">
                        Imprimir / Salvar PDF
                    </Button>
                </div>
            </div>

            <article className="print-page mx-auto my-6 w-full max-w-[210mm] bg-primary p-6 shadow-sm sm:p-10 print:my-0">
                <header className="flex items-start justify-between gap-4 border-b border-secondary pb-4">
                    <div className="flex items-center gap-3">
                        {oficina?.logoUrl ? (
                            <img src={oficina.logoUrl} alt="" className="h-12 w-auto max-w-32 object-contain" />
                        ) : (
                            <img src="/brand/logo.svg" alt="Maré Auto" className="h-7 w-auto" />
                        )}
                        <div className="text-sm">
                            {oficina?.nome && <p className="font-semibold text-primary">{oficina.nome}</p>}
                            {oficina?.cnpj && <p className="text-tertiary">CNPJ {oficina.cnpj}</p>}
                            {oficina?.endereco && <p className="text-tertiary">{oficina.endereco}</p>}
                            {oficina?.telefone && <p className="text-tertiary">{oficina.telefone}</p>}
                        </div>
                    </div>
                    <div className="text-right">
                        <h1 className="text-xl font-semibold text-primary">{title}</h1>
                        {subtitle && <p className="text-sm text-tertiary">{subtitle}</p>}
                    </div>
                </header>
                <div className="flex flex-col gap-6 pt-6">{children}</div>
            </article>
        </div>
    );
}

/** Seção da impressão: título pequeno em caixa alta + conteúdo; evita quebra de página no meio. */
export function PrintSection({ title, children, className }: { title: string; children: ReactNode; className?: string }) {
    return (
        <section className={cx("print-break-inside-avoid flex flex-col gap-2", className)}>
            <h2 className="text-xs font-semibold tracking-wider text-tertiary uppercase">{title}</h2>
            {children}
        </section>
    );
}
