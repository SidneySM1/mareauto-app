// AcceptanceSummary — prova dos aceites da OS (`AcceptanceRecord`): quem assinou, quando, por qual
// método e o hash curto do que foi aceito (TELAS §3.10). É o que dá segurança jurídica à oficina,
// então aparece no detalhe, na impressão e na página pública.
import { FileCheck02, ShieldTick } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import type { AceiteOs } from "@/lib/api/os";
import { ACCEPTANCE_KIND_LABELS, ACCEPTANCE_METHOD_LABELS, dataHora } from "@/lib/labels/os";
import { cx } from "@/utils/cx";

export interface AcceptanceSummaryProps {
    items: AceiteOs[];
    /** Mostra a imagem da assinatura (impressão e conferência). */
    showSignature?: boolean;
    emptyLabel?: string;
    className?: string;
}

export function AcceptanceSummary({ items, showSignature, emptyLabel = "Nenhum aceite registrado.", className }: AcceptanceSummaryProps) {
    if (items.length === 0) return <p className={cx("text-sm text-tertiary", className)}>{emptyLabel}</p>;

    return (
        <ul className={cx("flex flex-col gap-2", className)}>
            {items.map((aceite) => (
                <li key={aceite.id} className="flex flex-col gap-2 rounded-lg bg-secondary p-3">
                    <div className="flex flex-wrap items-center gap-2">
                        <FileCheck02 className="size-4 shrink-0 text-fg-success-primary" />
                        <span className="text-sm font-semibold text-primary">{ACCEPTANCE_KIND_LABELS[aceite.kind]}</span>
                        <Badge size="sm" color="gray" type="modern">
                            {ACCEPTANCE_METHOD_LABELS[aceite.metodo]}
                        </Badge>
                    </div>

                    <div className="flex flex-col gap-0.5 text-sm text-tertiary">
                        <span className="text-secondary">
                            {aceite.nomeAssinante}
                            {aceite.documentoAssinante ? ` · ${aceite.documentoAssinante}` : ""}
                            {aceite.vinculo ? ` · ${aceite.vinculo}` : ""}
                        </span>
                        <span className="tabular-nums">{dataHora(aceite.aceitoEm)}</span>
                        {aceite.testemunha && <span>Testemunha: {aceite.testemunha.nome}</span>}
                        {aceite.consentimentoMarketing !== null && (
                            <span>
                                Lembretes por WhatsApp: {aceite.consentimentoMarketing ? "autorizados" : "não autorizados"}
                            </span>
                        )}
                        <span className="flex items-center gap-1 text-xs text-quaternary">
                            <ShieldTick className="size-3.5 shrink-0" />
                            {/* Hash curto: identifica o documento aceito sem poluir a tela. */}
                            doc {aceite.hash.slice(0, 8)}
                        </span>
                    </div>

                    {showSignature && aceite.assinaturaUrl && (
                        <img
                            src={aceite.assinaturaUrl}
                            alt={`Assinatura de ${aceite.nomeAssinante}`}
                            className="h-16 w-auto self-start rounded bg-primary object-contain p-1"
                        />
                    )}
                </li>
            ))}
        </ul>
    );
}
