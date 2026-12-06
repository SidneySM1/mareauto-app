// Toggle de consentimento por finalidade (TELAS §3.14; contrato `ConsentToggle` de TELAS §4).
// Conceder exige evidência ("como o cliente autorizou?") — é o que a LGPD pede e o que a API cobra;
// por isso o toggle abre um campo de texto antes de salvar, em vez de gravar no clique.
import { useState } from "react";
import { InfoCircle } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Toggle } from "@/components/base/toggle/toggle";
import type { ConsentPurpose } from "@/lib/api/types";
import { CONSENT_PURPOSE_HINTS, CONSENT_PURPOSE_LABELS } from "@/lib/labels/clientes";
import { cx } from "@/utils/cx";

export interface ConsentToggleProps {
    finalidade: ConsentPurpose;
    concedido: boolean;
    /** Chamado só depois da confirmação; `evidencia` vem preenchida ao conceder. */
    onChange: (concedido: boolean, evidencia: string) => Promise<unknown> | void;
    isDisabled?: boolean;
    isSaving?: boolean;
    className?: string;
}

const EVIDENCIA_PADRAO: Record<ConsentPurpose, { conceder: string; revogar: string }> = {
    Transactional: { conceder: "autorizou na recepção", revogar: "pediu para não receber avisos" },
    Marketing: { conceder: "autorizou por telefone", revogar: "pediu para não receber novidades" },
};

export function ConsentToggle({ finalidade, concedido, onChange, isDisabled, isSaving, className }: ConsentToggleProps) {
    const [pendente, setPendente] = useState<boolean | null>(null);
    const [evidencia, setEvidencia] = useState("");

    const emConfirmacao = pendente !== null;

    function iniciar(proximo: boolean) {
        setPendente(proximo);
        setEvidencia(proximo ? EVIDENCIA_PADRAO[finalidade].conceder : EVIDENCIA_PADRAO[finalidade].revogar);
    }

    async function confirmar() {
        if (pendente === null) return;
        await onChange(pendente, evidencia.trim());
        setPendente(null);
    }

    return (
        <div className={cx("flex flex-col gap-3 rounded-xl bg-primary p-4 ring-1 ring-secondary ring-inset", className)}>
            <Toggle
                size="md"
                label={CONSENT_PURPOSE_LABELS[finalidade]}
                hint={CONSENT_PURPOSE_HINTS[finalidade]}
                isSelected={emConfirmacao ? !!pendente : concedido}
                isDisabled={isDisabled || isSaving}
                onChange={iniciar}
                className="w-full"
            />

            {finalidade === "Transactional" && !concedido && !emConfirmacao && (
                <p className="flex items-start gap-1.5 text-xs text-warning-primary">
                    <InfoCircle className="mt-0.5 size-3.5 shrink-0" />
                    Sem este consentimento o cliente não recebe aviso de orçamento, carro pronto nem entrega.
                </p>
            )}

            {emConfirmacao && (
                <div className="flex flex-col gap-3 border-t border-secondary pt-3">
                    <Input
                        label={pendente ? "Como o cliente autorizou?" : "Como o cliente pediu para sair?"}
                        size="md"
                        placeholder="Ex.: autorizou por telefone em 06/12"
                        value={evidencia}
                        onChange={setEvidencia}
                        isRequired={!!pendente}
                        hint="Fica registrado no histórico com data, usuário e IP."
                    />
                    <div className="flex flex-col gap-2 sm:flex-row sm:justify-end">
                        <Button color="secondary" size="md" className="min-h-11" onClick={() => setPendente(null)} isDisabled={isSaving}>
                            Cancelar
                        </Button>
                        <Button
                            color={pendente ? "primary" : "primary-destructive"}
                            size="md"
                            className="min-h-11"
                            onClick={confirmar}
                            isLoading={isSaving}
                            showTextWhileLoading
                            isDisabled={!!pendente && evidencia.trim().length < 3}
                        >
                            {pendente ? "Registrar autorização" : "Registrar saída"}
                        </Button>
                    </div>
                </div>
            )}
        </div>
    );
}
