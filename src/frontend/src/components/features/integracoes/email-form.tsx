// Formulário do card E-mail (SMTP) — INT-09, INTEGRACOES §10. A configuração já é salva; o envio
// de verdade (convite, recuperação de senha, alertas críticos) entra numa próxima entrega. Sem
// SMTP, o sistema mostra os links na tela em vez de mandar por e-mail.
import { Input } from "@/components/base/input/input";
import { Toggle } from "@/components/base/toggle/toggle";
import { type IntegrationFormProps, booleano, numero, texto } from "./form-contract";
import { SecretInput } from "./secret-input";

export function EmailForm({ detalhe, config, segredos, limpar, onConfig, onSegredo, onLimpar, isSaving }: IntegrationFormProps) {
    return (
        <div className="flex flex-col gap-5">
            <p className="rounded-lg bg-secondary px-3 py-2 text-sm text-secondary">
                Sem SMTP nada para de funcionar: o convite da equipe e a recuperação de senha mostram o link na tela para você copiar.
            </p>

            <div className="grid grid-cols-1 gap-3 sm:grid-cols-[1fr_auto]">
                <Input
                    label="Servidor SMTP"
                    placeholder="smtp.seuprovedor.com"
                    value={texto(config, "host")}
                    onChange={(v) => onConfig("host", v)}
                    isDisabled={isSaving}
                />
                <Input
                    label="Porta"
                    type="number"
                    value={String(numero(config, "porta", 587))}
                    onChange={(v) => onConfig("porta", Number(v) || 587)}
                    isDisabled={isSaving}
                />
            </div>

            <Toggle
                size="sm"
                label="Usar TLS"
                hint="Deixe ligado, salvo se o seu provedor pedir o contrário."
                isSelected={booleano(config, "tls", true)}
                isDisabled={isSaving}
                onChange={(v) => onConfig("tls", v)}
            />

            <Input
                label="Usuário"
                value={texto(config, "usuario")}
                onChange={(v) => onConfig("usuario", v)}
                isDisabled={isSaving}
                autoComplete="off"
            />

            <SecretInput
                label="Senha"
                campo="senha"
                resumo={detalhe.segredos.senha}
                valor={segredos.senha ?? ""}
                marcadoParaLimpar={limpar.includes("senha")}
                onChange={(v) => onSegredo("senha", v)}
                onLimpar={(v) => onLimpar("senha", v)}
                isDisabled={isSaving}
            />

            <Input
                label="Remetente"
                placeholder="oficina@suaoficina.com.br"
                type="email"
                value={texto(config, "remetente")}
                onChange={(v) => onConfig("remetente", v)}
                isDisabled={isSaving}
                hint="Endereço que aparece como quem enviou."
            />
        </div>
    );
}
