// Chip de evidência: o fato que gerou a sugestão, e de onde ele veio (TELAS §5.2).
//
// POR QUE ISTO EXISTE: o Radar pede para alguém LIGAR para um cliente. A primeira pergunta de quem
// vai ligar é "como você sabe?", e a resposta não pode ser "o sistema disse". O chip mostra o fato
// curto ("Último óleo há 11 meses") e, ao toque, abre a origem: OS, data, km e quem registrou, com
// atalho para abrir a OS. Sem isso o deck é palpite com cara de sistema, e a equipe desconfia na
// primeira vez que erra.
import { useState } from "react";
import { ArrowRight, FileSearch02 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import type { SinalDoRadar } from "@/lib/api/radar";
import { RADAR_EVIDENCE_COLORS } from "@/lib/labels/radar";
import { cx } from "@/utils/cx";

export interface EvidenceChipProps {
    sinal: SinalDoRadar;
    /** Abre a OS de origem (quando o sinal veio de uma). */
    onAbrirOs?: (osId: string) => void;
    className?: string;
}

/** Data ISO (`yyyy-MM-dd`) em pt-BR; devolve null quando não há data. */
function dataBr(iso: string | null | undefined) {
    if (!iso) return null;
    const [ano, mes, dia] = iso.slice(0, 10).split("-");
    return dia && mes && ano ? `${dia}/${mes}/${ano}` : null;
}

export function EvidenceChip({ sinal, onAbrirOs, className }: EvidenceChipProps) {
    const [aberto, setAberto] = useState(false);
    const data = dataBr(sinal.sourceDate);
    const ehOs = sinal.sourceEntityType === "ServiceOrder" || sinal.sourceLabel?.startsWith("OS #");

    return (
        <>
            <button
                type="button"
                onClick={() => setAberto(true)}
                aria-label={`Ver de onde veio: ${sinal.label}`}
                className={cx(
                    // min-h-9 e não 11: o chip é informação, não ação principal — mas ainda é
                    // tocável com o dedo sujo de graxa porque a área inclui o padding horizontal.
                    "inline-flex min-h-9 shrink-0 items-center gap-1.5 rounded-full bg-primary px-3 text-xs font-medium whitespace-nowrap ring-1 ring-inset outline-focus-ring transition hover:bg-primary_hover focus-visible:outline-2",
                    RADAR_EVIDENCE_COLORS[sinal.priority],
                    className,
                )}
            >
                <FileSearch02 className="size-3.5 shrink-0" />
                {sinal.label}
            </button>

            <BottomSheet
                open={aberto}
                onClose={() => setAberto(false)}
                title={sinal.label}
                description={sinal.sinalRotulo}
            >
                <div className="flex flex-col gap-4 pb-4">
                    <dl className="flex flex-col gap-3 rounded-xl bg-secondary p-4">
                        <Linha rotulo="Origem" valor={sinal.origemRotulo} />
                        {sinal.sourceLabel && <Linha rotulo="Registro" valor={sinal.sourceLabel} />}
                        {data && <Linha rotulo="Data" valor={data} />}
                        {sinal.detail && <Linha rotulo="O que consta" valor={sinal.detail} />}
                        <Linha rotulo="Faixa" valor={sinal.priorityRotulo} />
                    </dl>

                    <p className="text-sm text-tertiary">
                        Este fato saiu do histórico da oficina. Se estiver errado, use “Não se aplica · O dado está
                        errado” no cartão para corrigir a ficha e tirar o sinal de circulação.
                    </p>

                    {ehOs && sinal.sourceEntityId && onAbrirOs && (
                        <Button
                            color="secondary"
                            size="lg"
                            className="min-h-11"
                            iconTrailing={ArrowRight}
                            onClick={() => {
                                setAberto(false);
                                onAbrirOs(sinal.sourceEntityId!);
                            }}
                        >
                            Abrir {sinal.sourceLabel ?? "a OS"}
                        </Button>
                    )}
                </div>
            </BottomSheet>
        </>
    );
}

function Linha({ rotulo, valor }: { rotulo: string; valor: string }) {
    return (
        <div className="flex items-start justify-between gap-4">
            <dt className="text-sm text-tertiary">{rotulo}</dt>
            <dd className="text-right text-sm font-medium text-primary">{valor}</dd>
        </div>
    );
}
