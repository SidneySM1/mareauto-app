// Formulário do card Consulta de placa (INT-04; INTEGRACOES §3).
// Provedor none/apiplacas/apibrasil, credenciais por provedor, quota mensal e timeout.
// O teste COM PLACA de verdade é do módulo `veiculos` (POST /api/integracoes/placa/testar): o
// botão daqui só confere a configuração, para não gastar consulta paga sem o usuário pedir.
import { Input } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { PLATE_PROVEDOR_LABELS } from "@/lib/labels/integracoes";
import { type IntegrationFormProps, numero, texto } from "./form-contract";
import { SecretInput } from "./secret-input";

const PROVEDORES = [
    { id: "none", label: PLATE_PROVEDOR_LABELS.none },
    { id: "apiplacas", label: PLATE_PROVEDOR_LABELS.apiplacas },
    { id: "apibrasil", label: PLATE_PROVEDOR_LABELS.apibrasil },
];

export function PlateForm({ detalhe, config, segredos, limpar, onConfig, onSegredo, onLimpar, isSaving }: IntegrationFormProps) {
    const provedor = texto(config, "provedor") || "none";

    return (
        <div className="flex flex-col gap-5">
            <Select
                label="Provedor"
                options={PROVEDORES}
                value={provedor}
                onChange={(v) => onConfig("provedor", v)}
                isDisabled={isSaving}
                hint="Sem provedor, a Nova entrada segue pelo caminho FIPE: marca › modelo › ano."
            />

            {provedor === "apiplacas" && (
                <SecretInput
                    label="Token da API Placas"
                    campo="token"
                    resumo={detalhe.segredos.token}
                    valor={segredos.token ?? ""}
                    marcadoParaLimpar={limpar.includes("token")}
                    onChange={(v) => onSegredo("token", v)}
                    onLimpar={(v) => onLimpar("token", v)}
                    isDisabled={isSaving}
                />
            )}

            {provedor === "apibrasil" && (
                <>
                    <SecretInput
                        label="Bearer token"
                        campo="bearerToken"
                        resumo={detalhe.segredos.bearerToken}
                        valor={segredos.bearerToken ?? ""}
                        marcadoParaLimpar={limpar.includes("bearerToken")}
                        onChange={(v) => onSegredo("bearerToken", v)}
                        onLimpar={(v) => onLimpar("bearerToken", v)}
                        isDisabled={isSaving}
                    />
                    <SecretInput
                        label="Device token"
                        campo="deviceToken"
                        resumo={detalhe.segredos.deviceToken}
                        valor={segredos.deviceToken ?? ""}
                        marcadoParaLimpar={limpar.includes("deviceToken")}
                        onChange={(v) => onSegredo("deviceToken", v)}
                        onLimpar={(v) => onLimpar("deviceToken", v)}
                        isDisabled={isSaving}
                    />
                </>
            )}

            {provedor !== "none" && (
                <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                    <Input
                        label="Consultas por mês contratadas"
                        type="number"
                        value={String(numero(config, "quotaMensal", 0) || "")}
                        onChange={(v) => onConfig("quotaMensal", v === "" ? null : Number(v) || 0)}
                        isDisabled={isSaving}
                        hint="Só para avisar quando passar de 80%."
                    />
                    <Input
                        label="Tempo limite (segundos)"
                        type="number"
                        value={String(numero(config, "timeoutSegundos", 12))}
                        onChange={(v) => onConfig("timeoutSegundos", Number(v) || 12)}
                        isDisabled={isSaving}
                    />
                </div>
            )}

            <p className="rounded-lg bg-secondary px-3 py-2 text-xs text-tertiary">
                Para testar com uma placa de verdade (e gastar uma consulta), use o botão "Testar com placa" na tela de Veículos. Cada
                consulta fica em cache por 30 dias.
            </p>
        </div>
    );
}
