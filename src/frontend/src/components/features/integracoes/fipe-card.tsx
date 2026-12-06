// Corpo do card FIPE (INT-05; INTEGRACOES §4). Funciona sem chave: aqui só o cache e o token
// opcional do Parallelum. "Limpar cache" e o status detalhado (mês de referência, itens em cache)
// pertencem ao módulo `veiculos` (GET/POST /api/integracoes/fipe/*), então este card não os chama.
import { Input } from "@/components/base/input/input";
import { Toggle } from "@/components/base/toggle/toggle";
import { type IntegrationFormProps, booleano, numero } from "./form-contract";
import { SecretInput } from "./secret-input";

export function FipeCard({ detalhe, config, segredos, limpar, onConfig, onSegredo, onLimpar, isSaving }: IntegrationFormProps) {
    return (
        <div className="flex flex-col gap-5">
            <p className="rounded-lg bg-secondary px-3 py-2 text-sm text-secondary">
                A tabela FIPE funciona sem chave. O token abaixo só é necessário se você assinar o plano pago do Parallelum.
            </p>

            <Toggle
                size="sm"
                label="Consultar a tabela FIPE"
                hint="Desligado, marca/modelo/ano são digitados à mão e o valor de referência fica vazio."
                isSelected={booleano(config, "enabled", true)}
                isDisabled={isSaving}
                onChange={(v) => onConfig("enabled", v)}
            />

            <SecretInput
                label="Token de assinatura (opcional)"
                campo="subscriptionToken"
                resumo={detalhe.segredos.subscriptionToken}
                valor={segredos.subscriptionToken ?? ""}
                marcadoParaLimpar={limpar.includes("subscriptionToken")}
                onChange={(v) => onSegredo("subscriptionToken", v)}
                onLimpar={(v) => onLimpar("subscriptionToken", v)}
                isDisabled={isSaving}
            />

            <Input
                label="Guardar respostas por (horas)"
                type="number"
                value={String(numero(config, "cacheHoras", 24))}
                onChange={(v) => onConfig("cacheHoras", Number(v) || 24)}
                isDisabled={isSaving}
                hint="A tabela muda uma vez por mês: 24 horas é mais do que suficiente."
            />

            <p className="text-xs text-tertiary">Para limpar o cache da FIPE, use a tela de Veículos.</p>
        </div>
    );
}
