// Formulário do card Webhooks de saída — INT-10, INTEGRACOES §10. Guarda a URL, os eventos e o
// segredo da assinatura; o envio com HMAC-SHA256 e retry entra numa próxima entrega.
import { Input } from "@/components/base/input/input";
import { Toggle } from "@/components/base/toggle/toggle";
import { ChipGroup } from "@/components/shared/chip-group";
import type { IntegracaoConfig } from "@/lib/api/integracoes";
import { type IntegrationFormProps, booleano, texto } from "./form-contract";
import { SecretInput } from "./secret-input";

/** Os eventos que fazem sentido para outro sistema ouvir (NOTIFICACOES §3). */
const EVENTOS = [
    { id: "service_order.created", label: "OS criada" },
    { id: "service_order.ready", label: "OS pronta" },
    { id: "service_order.delivered", label: "OS entregue" },
    { id: "quote.approved", label: "Orçamento aprovado" },
    { id: "quote.rejected", label: "Orçamento recusado" },
    { id: "payment.received", label: "Pagamento recebido" },
];

function eventos(config: IntegracaoConfig): string[] {
    const valor = config.eventos;
    if (!Array.isArray(valor)) return [];
    return valor.filter((v): v is string => typeof v === "string");
}

export function WebhooksForm({ detalhe, config, segredos, limpar, onConfig, onSegredo, onLimpar, isSaving }: IntegrationFormProps) {
    const selecionados = eventos(config);

    return (
        <div className="flex flex-col gap-5">
            <p className="rounded-lg bg-secondary px-3 py-2 text-sm text-secondary">
                O sistema avisa outro sistema quando algo acontece na oficina. Cada envio vai assinado com HMAC-SHA256 nos headers
                <code className="mx-1 font-mono text-xs">X-MareAuto-Signature</code>e
                <code className="mx-1 font-mono text-xs">X-MareAuto-Timestamp</code>.
            </p>

            <Input
                label="URL que recebe os eventos"
                placeholder="https://meu-sistema.com/mare-auto"
                value={texto(config, "url")}
                onChange={(v) => onConfig("url", v)}
                isDisabled={isSaving}
                isRequired
                hint="Precisa ser https e público: endereços da rede interna são recusados."
            />

            <div className="flex flex-col gap-1.5">
                <span className="text-sm font-medium text-secondary">Eventos</span>
                <ChipGroup
                    aria-label="Eventos enviados por webhook"
                    options={EVENTOS.map((e) => ({ ...e, isDisabled: isSaving }))}
                    value={selecionados}
                    onChange={(ids) => onConfig("eventos", ids)}
                    multiple
                />
                <span className="text-xs text-tertiary">Sem nenhum evento marcado, nada é enviado.</span>
            </div>

            <SecretInput
                label="Segredo da assinatura"
                campo="secret"
                resumo={detalhe.segredos.secret}
                valor={segredos.secret ?? ""}
                marcadoParaLimpar={limpar.includes("secret")}
                onChange={(v) => onSegredo("secret", v)}
                onLimpar={(v) => onLimpar("secret", v)}
                isDisabled={isSaving}
                hint="O outro sistema usa este valor para conferir que o aviso veio daqui."
            />

            <Toggle
                size="sm"
                label="Enviar os eventos"
                hint="Desligado, nada sai — útil para preparar a configuração antes de ligar."
                isSelected={booleano(config, "ativo")}
                isDisabled={isSaving}
                onChange={(v) => onConfig("ativo", v)}
            />
        </div>
    );
}
