// Casca das telas de autenticação (TELAS §3.1): no desktop, split com painel da marca à esquerda e card de 400 px
// sobre fundo brand suave à direita; no celular, só o formulário (coluna única, logo no topo).
import type { ReactNode } from "react";
import { BrandLogo } from "@/components/features/navigation/app-sidebar";

interface AuthLayoutProps {
    title: string;
    subtitle?: ReactNode;
    children: ReactNode;
    /** Links abaixo do formulário ("Esqueci a senha", "Voltar para entrar"). */
    footer?: ReactNode;
}

export function AuthLayout({ title, subtitle, children, footer }: AuthLayoutProps) {
    return (
        <div className="flex min-h-dvh">
            <aside className="relative hidden flex-1 flex-col overflow-hidden bg-brand-section p-10 text-white lg:flex" aria-hidden="true">
                {/* Ondas decorativas da maré */}
                <svg className="absolute inset-x-0 bottom-0 h-64 w-full text-white/10" viewBox="0 0 800 260" fill="none" preserveAspectRatio="none">
                    <path d="M0 160c80-50 160-50 240 0s160 50 240 0 160-50 240 0 80 50 80 0v100H0z" fill="currentColor" />
                    <path d="M0 200c80-50 160-50 240 0s160 50 240 0 160-50 240 0 80 50 80 0v60H0z" fill="currentColor" />
                </svg>
                <img src="/brand/logo-escuro.svg" alt="" className="relative h-8 w-fit" />
                <div className="relative m-auto max-w-md">
                    <p className="text-xs font-semibold tracking-wider text-white/70 uppercase">Gestão de oficina</p>
                    <h2 className="mt-5 text-display-sm font-semibold">O pátio inteiro na palma da mão.</h2>
                    <p className="mt-5 text-md text-white/85">
                        Entrada em menos de um minuto, orçamento aprovado pelo WhatsApp e o Radar lembrando o cliente de voltar.
                    </p>
                </div>
                <p className="relative text-sm text-white/70">© Maré Auto {new Date().getFullYear()}</p>
            </aside>

            <main className="flex flex-1 flex-col items-center justify-center bg-primary px-4 py-8 lg:bg-brand-primary">
                <div className="w-full max-w-[400px] lg:rounded-2xl lg:bg-primary lg:p-8 lg:shadow-lg lg:ring-1 lg:ring-secondary">
                    <BrandLogo className="mb-8 lg:hidden" />
                    <h1 className="text-display-xs font-semibold text-primary">{title}</h1>
                    {subtitle && <p className="mt-2 text-md text-tertiary">{subtitle}</p>}
                    <div className="mt-8">{children}</div>
                    {footer && <div className="mt-6 flex flex-col items-center gap-3 text-center text-sm">{footer}</div>}
                </div>
            </main>
        </div>
    );
}
