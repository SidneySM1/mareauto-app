// Card Pagamentos online (INT-06; INTEGRACOES §7). São TRÊS mundos diferentes num card só, e a
// escolha de cima manda no resto do formulário:
//
//   Sem intermediário → BR Code de PIX montado pelo nosso backend a partir da chave. Custa zero e o
//                       dinheiro cai direto na conta da oficina, mas o sistema NUNCA sabe se o
//                       cliente pagou: alguém confere o extrato e dá baixa à mão.
//   Asaas / Stripe    → cobrança registrada no provedor — PIX, CARTÃO (com parcelas) e BOLETO —, que
//                       avisa por webhook quando o dinheiro cai. A baixa é automática; há tarifa por
//                       cobrança e o dinheiro passa pela conta do provedor.
//
// Por isso o seletor é a primeira coisa da tela e os campos aparecem por provedor: mostrar chave
// PIX, chave de API do Asaas e chave do Stripe ao mesmo tempo faria o dono preencher os três
// achando que precisa dos três.
//
// A chave PIX não é segredo (é pública por natureza) e aparece normalmente; as chaves de API são
// segredo e vão pelo `SecretInput`, que nunca mostra o valor gravado.
import { useState } from "react";
import { useMutation } from "@tanstack/react-query";
import { Copy01, QrCode01 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Toggle } from "@/components/base/toggle/toggle";
import { ChipGroup } from "@/components/shared/chip-group";
import { errorMessage } from "@/lib/api";
import { type PixPrevia, integracoesApi } from "@/lib/api/integracoes";
import { notify } from "@/lib/notify";
import { type IntegrationFormProps, booleano, extraTexto, numero, texto } from "./form-contract";
import { SecretInput } from "./secret-input";

/** Os três valores que o backend aceita em `config.provedor` (minúsculo, como ele grava). */
const PROVEDORES = [
    { id: "estatico", label: "Sem intermediário" },
    { id: "asaas", label: "Asaas" },
    { id: "stripe", label: "Stripe" },
] as const;

/** Meios que Asaas e Stripe cobram. Dinheiro e cheque não entram: não há intermediário para isso. */
const MEIOS = [
    { id: "Pix", label: "PIX", hint: "Cai em segundos e tem a menor tarifa. Resolve no balcão." },
    { id: "Credit", label: "Cartão de crédito", hint: "Com parcelas. O cartão é digitado na página do provedor, nunca aqui." },
    { id: "Boleto", label: "Boleto", hint: "Compensa em até 3 dias úteis — serve para quem vai pagar depois." },
] as const;

const EXPLICACAO: Record<string, string> = {
    estatico:
        "PIX estático: o sistema gera o QR Code e o copia-e-cola, mas não recebe aviso de pagamento. " +
        "Quem recebeu confirma na mão no passo de pagamento. Não tem tarifa.",
    asaas:
        "O Asaas cobra por PIX, cartão de crédito e boleto, e avisa por webhook quando o dinheiro cai — " +
        "a baixa na OS é automática. Há tarifa por cobrança, e o Asaas exige CPF ou CNPJ do cliente para emitir.",
    stripe:
        "O Stripe cobra por PIX, cartão de crédito e boleto, e avisa por webhook quando o dinheiro cai — " +
        "a baixa na OS é automática. Há tarifa por cobrança, e a conta precisa estar habilitada para cada meio.",
};

export function PixForm({ detalhe, config, segredos, limpar, onConfig, onSegredo, onLimpar, isSaving }: IntegrationFormProps) {
    const [previa, setPrevia] = useState<PixPrevia | null>(null);

    const gerar = useMutation({
        mutationFn: () => integracoesApi.previaPix({ valor: 150 }),
        onSuccess: (p) => setPrevia(p),
        onError: (erro) => notify.warning("Não deu para gerar a prévia", errorMessage(erro)),
    });

    const provedor = (texto(config, "provedor") || "estatico").toLowerCase();
    const nome = texto(config, "nomeRecebedor");
    const cidade = texto(config, "cidade");
    const webhook = extraTexto(detalhe, provedor === "stripe" ? "webhookStripe" : "webhookAsaas");

    // `metodos` chega do backend como string[]; config vazia cai no padrão (os três ligados).
    const metodos = Array.isArray(config.metodos) ? (config.metodos as string[]) : ["Pix", "Credit", "Boleto"];

    async function copiar(valor: string, oque: string) {
        try {
            await navigator.clipboard.writeText(valor);
            notify.success(`${oque} copiada`);
        } catch {
            notify.warning("Não deu para copiar", "Selecione o texto e copie à mão.");
        }
    }

    return (
        <div className="flex flex-col gap-5">
            <div className="flex flex-col gap-2">
                <span className="text-sm font-medium text-secondary">Como a oficina recebe online</span>
                <ChipGroup
                    aria-label="Provedor de pagamentos"
                    allowEmpty={false}
                    options={PROVEDORES.map((p) => ({ id: p.id, label: p.label }))}
                    value={provedor}
                    onChange={(id) => id && onConfig("provedor", id)}
                />
                <p className="rounded-lg bg-secondary px-3 py-2 text-sm text-secondary">{EXPLICACAO[provedor]}</p>
            </div>

            {/* ── Sem intermediário: chave, nome e cidade do BR Code ───────────────── */}
            {provedor === "estatico" && (
                <>
                    <Input
                        label="Chave PIX"
                        placeholder="CPF, CNPJ, e-mail, telefone ou chave aleatória"
                        value={texto(config, "chave")}
                        onChange={(v: string) => onConfig("chave", v)}
                        isDisabled={isSaving}
                        isRequired
                    />

                    <Input
                        label="Nome do recebedor"
                        value={nome}
                        onChange={(v: string) => onConfig("nomeRecebedor", v)}
                        isDisabled={isSaving}
                        isRequired
                        isInvalid={nome.length > 25}
                        hint={nome.length > 25 ? "Máximo de 25 caracteres." : `${nome.length}/25 caracteres, sem acento.`}
                    />

                    <Input
                        label="Cidade do recebedor"
                        value={cidade}
                        onChange={(v: string) => onConfig("cidade", v)}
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
                                    <Button
                                        size="sm"
                                        color="tertiary"
                                        iconLeading={Copy01}
                                        onClick={() => copiar(previa.copiaECola, "Chave PIX")}
                                        className="min-h-11 w-max"
                                    >
                                        Copiar código
                                    </Button>
                                </div>
                            </div>
                        )}
                    </section>
                </>
            )}

            {/* ── Asaas ────────────────────────────────────────────────────────────── */}
            {provedor === "asaas" && (
                <>
                    <SecretInput
                        label="Chave de API do Asaas"
                        campo="asaasApiKey"
                        resumo={detalhe.segredos.asaasApiKey}
                        valor={segredos.asaasApiKey ?? ""}
                        marcadoParaLimpar={limpar.includes("asaasApiKey")}
                        onChange={(v) => onSegredo("asaasApiKey", v)}
                        onLimpar={(v) => onLimpar("asaasApiKey", v)}
                        isDisabled={isSaving}
                        hint="Painel do Asaas › Integrações › Chave de API."
                    />

                    <SecretInput
                        label="Token do webhook"
                        campo="asaasWebhookToken"
                        resumo={detalhe.segredos.asaasWebhookToken}
                        valor={segredos.asaasWebhookToken ?? ""}
                        marcadoParaLimpar={limpar.includes("asaasWebhookToken")}
                        onChange={(v) => onSegredo("asaasWebhookToken", v)}
                        onLimpar={(v) => onLimpar("asaasWebhookToken", v)}
                        isDisabled={isSaving}
                        hint="Invente um token, repita no cadastro do webhook no Asaas. Sem ele nenhum aviso de pagamento é aceito."
                    />
                </>
            )}

            {/* ── Stripe ───────────────────────────────────────────────────────────── */}
            {provedor === "stripe" && (
                <>
                    <SecretInput
                        label="Chave secreta do Stripe"
                        campo="stripeSecretKey"
                        resumo={detalhe.segredos.stripeSecretKey}
                        valor={segredos.stripeSecretKey ?? ""}
                        marcadoParaLimpar={limpar.includes("stripeSecretKey")}
                        onChange={(v) => onSegredo("stripeSecretKey", v)}
                        onLimpar={(v) => onLimpar("stripeSecretKey", v)}
                        isDisabled={isSaving}
                        placeholder="sk_live_… ou sk_test_…"
                        hint="Painel do Stripe › Desenvolvedores › Chaves de API."
                    />

                    <SecretInput
                        label="Segredo do webhook"
                        campo="stripeWebhookSecret"
                        resumo={detalhe.segredos.stripeWebhookSecret}
                        valor={segredos.stripeWebhookSecret ?? ""}
                        marcadoParaLimpar={limpar.includes("stripeWebhookSecret")}
                        onChange={(v) => onSegredo("stripeWebhookSecret", v)}
                        onLimpar={(v) => onLimpar("stripeWebhookSecret", v)}
                        isDisabled={isSaving}
                        placeholder="whsec_…"
                        hint="Aparece ao cadastrar o endpoint no Stripe. Sem ele nenhum aviso de pagamento é aceito."
                    />
                </>
            )}

            {/* ── Comum aos dois intermediários ─────────────────────────────────────── */}
            {provedor !== "estatico" && (
                <>
                    <fieldset className="flex flex-col gap-3">
                        <legend className="text-sm font-medium text-secondary">Meios que a oficina aceita</legend>
                        <p className="text-xs text-tertiary">
                            Desligue o que não quiser oferecer: cartão tem tarifa bem maior que PIX, e boleto leva até três dias úteis para compensar (não serve
                            para liberar o carro na hora).
                        </p>

                        {MEIOS.map((m) => (
                            <Toggle
                                key={m.id}
                                size="sm"
                                label={m.label}
                                hint={m.hint}
                                isSelected={metodos.includes(m.id)}
                                isDisabled={isSaving}
                                onChange={(v) => onConfig("metodos", v ? [...metodos, m.id] : metodos.filter((x) => x !== m.id))}
                            />
                        ))}
                    </fieldset>

                    {metodos.includes("Credit") && (
                        <Input
                            label="Máximo de parcelas no cartão"
                            type="number"
                            value={String(numero(config, "maxParcelas", 6))}
                            onChange={(v: string) => onConfig("maxParcelas", Math.min(12, Math.max(1, Number(v) || 6)))}
                            isDisabled={isSaving}
                            hint="1 a 12. Acima de 6 a tarifa do provedor costuma comer o lucro do serviço."
                        />
                    )}

                    <Toggle
                        size="sm"
                        label="Deixar o cliente escolher na página do provedor"
                        hint="Gera um link único para mandar por WhatsApp; o cliente decide entre os meios acima."
                        isSelected={booleano(config, "permitirClienteEscolher", true)}
                        isDisabled={isSaving}
                        onChange={(v) => onConfig("permitirClienteEscolher", v)}
                    />

                    <Toggle
                        size="sm"
                        label="Ambiente de testes"
                        hint="Sandbox do Asaas / chave sk_test do Stripe. Nenhum dinheiro de verdade entra."
                        isSelected={booleano(config, "sandbox")}
                        isDisabled={isSaving}
                        onChange={(v) => onConfig("sandbox", v)}
                    />

                    <Input
                        label="O QR vence em (minutos)"
                        type="number"
                        value={String(numero(config, "expiraMinutos", 60))}
                        onChange={(v: string) => onConfig("expiraMinutos", Number(v) || 60)}
                        isDisabled={isSaving}
                        hint="Uma hora é o padrão: tempo de o cliente abrir o app sem o código sobreviver ao dia."
                    />

                    {webhook && (
                        <section className="flex flex-col gap-2" aria-label="Webhook de pagamento">
                            <h3 className="text-sm font-medium text-secondary">URL do webhook (aviso de pagamento)</h3>
                            <p className="text-xs text-tertiary">
                                Cole esta URL no painel do {provedor === "stripe" ? "Stripe" : "Asaas"}, nos eventos de pagamento recebido. É por ela que a
                                baixa chega sozinha.
                            </p>
                            <p className="rounded-lg bg-secondary px-3 py-2 font-mono text-xs break-all text-secondary">{webhook}</p>
                            <Button size="sm" color="secondary" iconLeading={Copy01} onClick={() => copiar(webhook, "URL")} className="min-h-11 w-max">
                                Copiar URL
                            </Button>
                        </section>
                    )}
                </>
            )}
        </div>
    );
}
