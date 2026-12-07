// Abas do módulo financeiro (TELAS §3.20): Hoje · A receber · Comissões.
//
// São TRÊS ROTAS e não três estados de uma tela porque cada uma responde a uma pergunta diferente e
// as pessoas chegam direto nelas por link (o KPI "Vencido" aponta para /financeiro/receber, o sino
// de `receivable.overdue` também). Navegação por link, então, e não por estado local — o botão
// Voltar do navegador precisa funcionar.
import { NavLink } from "react-router";
import { ABAS_DO_FINANCEIRO, type AbaDoFinanceiro } from "@/lib/labels/financeiro";
import { cx } from "@/utils/cx";

export function AbasDoFinanceiro({ atual }: { atual: AbaDoFinanceiro }) {
    return (
        <nav aria-label="Seções do financeiro" className="-mx-4 overflow-x-auto px-4 lg:mx-0 lg:px-0">
            <ul className="flex min-w-max gap-1 border-b border-secondary">
                {ABAS_DO_FINANCEIRO.map((aba) => (
                    <li key={aba.id}>
                        <NavLink
                            to={aba.href}
                            end
                            aria-current={aba.id === atual ? "page" : undefined}
                            className={cx(
                                "flex min-h-11 items-center px-3 text-sm font-semibold transition",
                                aba.id === atual ? "-mb-px border-b-2 border-brand text-brand-secondary" : "text-quaternary hover:text-secondary",
                            )}
                        >
                            {aba.label}
                        </NavLink>
                    </li>
                ))}
            </ul>
        </nav>
    );
}
