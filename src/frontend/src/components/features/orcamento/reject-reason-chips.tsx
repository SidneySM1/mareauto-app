// Chips de motivo de recusa (TELAS §3.32; DOMINIO §2.7 `QuoteRejectionReason`). Obrigatórios quando
// o cliente recusa TUDO — é o dado que alimenta o relatório de perda e os sinais do Radar, e é o
// único jeito de a oficina saber se perdeu por preço ou por prazo.
//
// Serve ao link público (cliente) e ao registro manual (Recepção), por isso é um componente só, com
// alvos de 44 px e texto nas palavras do cliente.
import { ChipGroup } from "@/components/shared/chip-group";
import type { QuoteRejectionReason } from "@/lib/api/types";
import { QUOTE_REJECTION_REASONS, quoteRejectionReasonLabel } from "@/lib/labels/orcamento";
import { cx } from "@/utils/cx";

export interface RejectReasonChipsProps {
    value: QuoteRejectionReason | null;
    onChange: (value: QuoteRejectionReason | null) => void;
    observacao: string;
    onObservacaoChange: (value: string) => void;
    /** Mostra o aviso de obrigatório (depois de a pessoa tentar enviar sem escolher). */
    isInvalid?: boolean;
    isDisabled?: boolean;
    label?: string;
    className?: string;
}

const OPCOES = QUOTE_REJECTION_REASONS.map((id) => ({ id, label: quoteRejectionReasonLabel(id) }));

export function RejectReasonChips({
    value,
    onChange,
    observacao,
    onObservacaoChange,
    isInvalid,
    isDisabled,
    label = "Por que não vai fazer agora?",
    className,
}: RejectReasonChipsProps) {
    return (
        <div className={cx("flex flex-col gap-3", className)}>
            <div className="flex flex-col gap-2">
                <span className="text-sm font-medium text-secondary">{label}</span>
                <ChipGroup
                    aria-label={label}
                    options={OPCOES}
                    value={value}
                    onChange={(id) => onChange((id as QuoteRejectionReason | null) ?? null)}
                    allowEmpty={false}
                />
                {isInvalid && !value && (
                    <p role="alert" className="text-sm text-error-primary">
                        Escolha um motivo para continuar.
                    </p>
                )}
            </div>

            <label className="flex flex-col gap-1.5">
                <span className="text-sm font-medium text-secondary">
                    Quer contar mais? <span className="font-normal text-tertiary">(opcional)</span>
                </span>
                <textarea
                    rows={3}
                    maxLength={200}
                    value={observacao}
                    disabled={isDisabled}
                    onChange={(e) => onObservacaoChange(e.target.value)}
                    placeholder="Ex.: vou comparar o preço, volto na semana que vem"
                    className="w-full resize-none rounded-lg bg-primary px-3 py-2 text-md text-primary ring-1 ring-secondary outline-hidden ring-inset placeholder:text-placeholder focus:ring-2 focus:ring-brand disabled:bg-disabled_subtle"
                />
                <span className="self-end text-xs text-tertiary tabular-nums">{observacao.length}/200</span>
            </label>
        </div>
    );
}
