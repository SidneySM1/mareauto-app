// Checklist de boas-vindas (TELAS §3.2, first-run, dismissível): dados da oficina, logo, módulos,
// catálogo, WhatsApp, equipe, primeira entrada.
//
// POR QUE O "DISPENSAR" É LOCAL: não existe coluna de "checklist dispensado" em `TenantSettings`
// (que é da fundação) e inventar uma não vale o custo — a dispensa é uma preferência de QUEM OLHA,
// não da oficina. Fica em `localStorage` por usuário, com try/catch porque em modo privado o
// armazenamento lança. Quando os sete itens estiverem feitos o servidor para de mandar o bloco e o
// cartão desaparece sozinho, dispensado ou não.
//
// O estado de "feito" é do SERVIDOR, nunca local: marcar aqui faria o dono riscar "WhatsApp
// conectado" sem conectar nada.
import { useState } from "react";
import { ArrowRight, CheckCircle, Rocket01, XClose } from "@untitledui/icons";
import { Link } from "react-router";
import { Button } from "@/components/base/buttons/button";
import { ButtonUtility } from "@/components/base/buttons/button-utility";
import { FeaturedIcon } from "@/components/foundations/featured-icon/featured-icon";
import type { BoasVindas } from "@/lib/api/relatorios";
import { ICONE_DE_BOAS_VINDAS } from "@/lib/labels/relatorios";
import { cx } from "@/utils/cx";

export interface OnboardingChecklistProps {
    boasVindas: BoasVindas;
    /** Id do usuário: a dispensa é por pessoa, não por navegador. */
    usuarioId?: string | null;
    className?: string;
}

const PREFIXO = "mare_onboarding_dispensado";

export function chaveDeDispensa(usuarioId?: string | null): string {
    return `${PREFIXO}:${usuarioId ?? "anon"}`;
}

function leuDispensa(usuarioId?: string | null): boolean {
    try {
        return localStorage.getItem(chaveDeDispensa(usuarioId)) === "1";
    } catch {
        // Armazenamento bloqueado (modo privado) ou ausente (teste em Node): mostra o checklist.
        return false;
    }
}

function gravaDispensa(usuarioId?: string | null) {
    try {
        localStorage.setItem(chaveDeDispensa(usuarioId), "1");
    } catch {
        // Sem armazenamento a dispensa não sobrevive ao recarregar — e isso é aceitável.
    }
}

export function OnboardingChecklist({ boasVindas, usuarioId, className }: OnboardingChecklistProps) {
    const [dispensado, setDispensado] = useState(() => leuDispensa(usuarioId));
    if (dispensado) return null;

    const { itens, feitos, total } = boasVindas;
    const proximo = itens.find((i) => !i.feito);
    const percentual = total === 0 ? 0 : Math.round((feitos / total) * 100);

    return (
        <section
            aria-labelledby="boas-vindas-titulo"
            className={cx("flex flex-col gap-4 rounded-xl bg-brand-primary p-4 ring-1 ring-brand ring-inset", className)}
        >
            <div className="flex items-start gap-3">
                <FeaturedIcon icon={Rocket01} theme="modern" color="brand" size="md" className="shrink-0 max-sm:hidden" />
                <div className="min-w-0 flex-1">
                    <h2 id="boas-vindas-titulo" className="text-md font-semibold text-primary">
                        Primeiros passos
                    </h2>
                    <p className="text-sm text-tertiary">
                        {feitos} de {total} prontos. {proximo ? `Próximo: ${proximo.rotulo}.` : "Tudo pronto!"}
                    </p>
                </div>
                <ButtonUtility
                    size="xs"
                    color="tertiary"
                    icon={XClose}
                    tooltip="Dispensar"
                    aria-label="Dispensar os primeiros passos"
                    onClick={() => {
                        gravaDispensa(usuarioId);
                        setDispensado(true);
                    }}
                />
            </div>

            <div
                className="h-2 overflow-hidden rounded-full bg-secondary"
                role="progressbar"
                aria-valuenow={percentual}
                aria-valuemin={0}
                aria-valuemax={100}
                aria-label="Progresso dos primeiros passos"
            >
                <div className="h-full rounded-full bg-brand-solid transition-[width]" style={{ width: `${percentual}%` }} />
            </div>

            <ul className="grid gap-1.5 sm:grid-cols-2">
                {itens.map((item) => {
                    const Icone = item.feito ? CheckCircle : (ICONE_DE_BOAS_VINDAS[item.chave] ?? ArrowRight);
                    return (
                        // `key` é a chave do item (estável no servidor), não o índice.
                        <li key={item.chave}>
                            <Link
                                to={item.link}
                                className={cx(
                                    "flex min-h-11 items-center gap-2 rounded-lg px-2 text-sm outline-focus-ring transition hover:bg-primary focus-visible:outline-2 focus-visible:-outline-offset-2",
                                    item.feito ? "text-tertiary" : "font-medium text-primary",
                                )}
                            >
                                <Icone className={cx("size-4 shrink-0", item.feito ? "text-success-primary" : "text-fg-brand-primary")} aria-hidden="true" />
                                <span className={cx("min-w-0 truncate", item.feito && "line-through")}>{item.rotulo}</span>
                            </Link>
                        </li>
                    );
                })}
            </ul>

            {proximo && (
                <div className="mt-auto">
                    <Button color="primary" size="md" href={proximo.link} iconTrailing={ArrowRight} className="min-h-11 w-full sm:w-auto">
                        {proximo.rotulo}
                    </Button>
                </div>
            )}
        </section>
    );
}
