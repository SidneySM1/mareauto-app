// Formulário do card PIX (INT-06; INTEGRACOES §7). Sem intermediário: o BR Code é gerado no
// backend e a conciliação é manual. A chave PIX não é segredo (é pública por natureza), então
// aparece normalmente no campo.
// A prévia mostra o QR de verdade (SVG vindo do backend) para o dono conferir antes de usar.
import { useState } from "react";
import { Copy01, QrCode01 } from "@untitledui/icons";
import { useMutation } from "@tanstack/react-query";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Toggle } from "@/components/base/toggle/toggle";
import { errorMessage } from "@/lib/api";
import { integracoesApi, type PixPrevia } from "@/lib/api/integracoes";
import { notify } from "@/lib/notify";
import { type IntegrationFormProps, booleano, texto } from "./form-contract";

export function PixForm({ config, onConfig, isSaving }: IntegrationFormProps) {
    const [previa, setPrevia] = useState<PixPrevia | null>(null);

    const gerar = useMutation({
        mutationFn: () => integracoesApi.previaPix({ valor: 150 }),
        onSuccess: (p) => setPrevia(p),
        onError: (erro) => notify.warning("Não deu para gerar a prévia", errorMessage(erro)),
    });

    const nome = texto(config, "nomeRecebedor");
    const cidade = texto(config, "cidade");

    async function copiar() {
        if (!previa) return;
        try {
            await navigator.clipboard.writeText(previa.copiaECola);
            notify.success("Código PIX copiado");
        } catch {
            notify.warning("Não deu para copiar", "Selecione o texto e copie à mão.");
        }
    }

    return (
        <div className="flex flex-col gap-5">
            <p className="rounded-lg bg-secondary px-3 py-2 text-sm text-secondary">
                PIX estático: o sistema gera o QR Code e o copia-e-cola, mas não recebe aviso de pagamento. Quem recebeu confirma na mão no
                passo de pagamento.
            </p>

            <Input
                label="Chave PIX"
                placeholder="CPF, CNPJ, e-mail, telefone ou chave aleatória"
                value={texto(config, "chave")}
                onChange={(v) => onConfig("chave", v)}
                isDisabled={isSaving}
                isRequired
            />

            <Input
                label="Nome do recebedor"
                value={nome}
                onChange={(v) => onConfig("nomeRecebedor", v)}
                isDisabled={isSaving}
                isRequired
                isInvalid={nome.length > 25}
                hint={nome.length > 25 ? "Máximo de 25 caracteres." : `${nome.length}/25 caracteres, sem acento.`}
            />

            <Input
                label="Cidade do recebedor"
                value={cidade}
                onChange={(v) => onConfig("cidade", v)}
                isDisabled={isSaving}
                isRequired
                isInvalid={cidade.length > 15}
                hint={cidade.length > 15 ? "Máximo de 15 caracteres." : `${cidade.length}/15 caracteres, sem acento.`}
            />

            <Toggle
                size="sm"
                label="Já colocar o valor no QR Code"
                hint="Desligado, o cliente digita o valor no app do banco."
                isSelected={booleano(config, "gerarComValor", true)}
                isDisabled={isSaving}
                onChange={(v) => onConfig("gerarComValor", v)}
            />

            <section className="flex flex-col gap-3 rounded-lg bg-secondary p-3" aria-label="Prévia do QR Code">
                <Button
                    size="sm"
                    color="secondary"
                    iconLeading={QrCode01}
                    onClick={() => gerar.mutate()}
                    isLoading={gerar.isPending}
                    isDisabled={isSaving}
                    className="min-h-11 w-max"
                >
                    Ver prévia de R$ 150,00
                </Button>

                {previa && (
                    <div className="flex flex-col items-start gap-3 sm:flex-row sm:items-center">
                        {/* SVG gerado pelo nosso backend; não há HTML de terceiro aqui. */}
                        <div
                            className="size-40 shrink-0 rounded-lg bg-white p-2 ring-1 ring-secondary ring-inset [&>svg]:size-full"
                            // eslint-disable-next-line react/no-danger
                            dangerouslySetInnerHTML={{ __html: previa.qrSvg }}
                            role="img"
                            aria-label="Prévia do QR Code do PIX"
                        />
                        <div className="flex min-w-0 flex-col gap-2">
                            <p className="font-mono text-xs break-all text-tertiary">{previa.copiaECola}</p>
                            <Button size="sm" color="tertiary" iconLeading={Copy01} onClick={copiar} className="min-h-11 w-max">
                                Copiar código
                            </Button>
                        </div>
                    </div>
                )}
            </section>
        </div>
    );
}
