// Formulário do card WhatsApp (uazapi) — TELAS §3.28, INTEGRACOES §1.
// Servidor + token da instância, estado da sessão com ponto de cor, número pareado, grupo padrão
// via "Listar grupos", delays e limite por minuto, URL do webhook para copiar, e os dois avisos
// fixos (chip dedicado e token de instância).
import { useState } from "react";
import { Copy01, RefreshCw01, Users01 } from "@untitledui/icons";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { WhatsAppStatusDot } from "@/components/shared/whats-app-status-dot";
import { integracoesApi, integracoesKeys, type WhatsAppEstado } from "@/lib/api/integracoes";
import { errorMessage } from "@/lib/api";
import { useAuth } from "@/lib/auth";
import { AVISO_CHIP_DEDICADO, AVISO_TOKEN_DE_INSTANCIA } from "@/lib/labels/integracoes";
import { notify } from "@/lib/notify";
import { fromWhatsAppId } from "@/utils/phone";
import { type IntegrationFormProps, extraTexto, numero, texto } from "./form-contract";
import { SecretInput } from "./secret-input";

export function UazapiForm({ detalhe, config, segredos, limpar, onConfig, onSegredo, onLimpar, isSaving }: IntegrationFormProps) {
    const { tenant } = useAuth();
    const tenantId = tenant?.id ?? null;
    const queryClient = useQueryClient();
    const [gruposAbertos, setGruposAbertos] = useState(false);

    const status = useQuery({
        queryKey: integracoesKeys.statusWhatsApp(tenantId),
        queryFn: () => integracoesApi.statusWhatsApp(),
        enabled: detalhe.enabled,
        staleTime: 60_000,
    });

    // Grupos só são buscados quando o usuário pede: a chamada vai até a instância da oficina.
    const grupos = useQuery({
        queryKey: integracoesKeys.grupos(tenantId),
        queryFn: () => integracoesApi.listarGrupos(),
        enabled: gruposAbertos,
        staleTime: 5 * 60_000,
    });

    const rotacionar = useMutation({
        mutationFn: () => integracoesApi.rotacionarWebhook(),
        onSuccess: () => {
            notify.success("URL do webhook trocada", "Atualize a URL no painel da uazapi; a antiga deixou de valer.");
            queryClient.invalidateQueries({ queryKey: integracoesKeys.todas(tenantId) });
        },
        onError: (erro) => notify.warning("Não deu para trocar a URL", errorMessage(erro)),
    });

    const estado = (status.data?.estado ?? (extraTexto(detalhe, "sessao") as WhatsAppEstado | null) ?? "unknown") as WhatsAppEstado;
    const numeroPareado = status.data?.numero ?? extraTexto(detalhe, "numeroPareado");
    const webhookUrl = extraTexto(detalhe, "webhookUrl");
    const grupoAtual = texto(config, "grupoJid");

    const opcoesDeGrupo = [
        { id: "", label: "Sem grupo da oficina" },
        ...(grupos.data ?? []).map((g) => ({ id: g.id, label: g.label })),
        // O grupo já salvo continua selecionável mesmo antes de a lista carregar.
        ...(grupoAtual && !(grupos.data ?? []).some((g) => g.id === grupoAtual)
            ? [{ id: grupoAtual, label: `${grupoAtual} (salvo)` }]
            : []),
    ];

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
            {/* Aviso que não pode ser fechado: é o risco de perder o número da oficina. */}
            <p className="rounded-lg bg-warning-primary px-3 py-2 text-sm text-warning-primary">{AVISO_CHIP_DEDICADO}</p>

            <Input
                label="Servidor da sua instância"
                placeholder="https://minha.uazapi.com"
                value={texto(config, "baseUrl")}
                onChange={(v) => onConfig("baseUrl", v)}
                isDisabled={isSaving}
                hint="Endereço https da instância uazapi da oficina."
                isRequired
            />

            <SecretInput
                label="Token da instância"
                campo="token"
                resumo={detalhe.segredos.token}
                valor={segredos.token ?? ""}
                marcadoParaLimpar={limpar.includes("token")}
                onChange={(v) => onSegredo("token", v)}
                onLimpar={(v) => onLimpar("token", v)}
                hint={AVISO_TOKEN_DE_INSTANCIA}
                isDisabled={isSaving}
            />

            <section className="flex flex-col gap-2 rounded-lg bg-secondary p-3" aria-label="Estado da sessão">
                <div className="flex items-start justify-between gap-3">
                    <WhatsAppStatusDot estado={estado} showHint />
                    <Button
                        size="sm"
                        color="tertiary"
                        iconLeading={RefreshCw01}
                        onClick={() => status.refetch()}
                        isLoading={status.isFetching}
                        isDisabled={!detalhe.enabled}
                        className="min-h-11"
                    >
                        Atualizar
                    </Button>
                </div>
                {/* Formatado, e não os dígitos crus: esta linha existe para a pessoa CONFERIR se
                    pareou o aparelho certo, e "5585994308471" não se confere de relance. */}
                <p className="text-xs text-tertiary">
                    {numeroPareado ? `Número pareado: ${fromWhatsAppId(numeroPareado)}` : "Nenhum número pareado ainda."}
                </p>
            </section>

            <div className="flex flex-col gap-2">
                <Select
                    label="Grupo da oficina"
                    options={opcoesDeGrupo}
                    value={grupoAtual}
                    onChange={(v) => onConfig("grupoJid", v)}
                    isDisabled={isSaving}
                    hint="Avisos internos (OS pronta, peça chegou) podem ir para um grupo. Opcional."
                />
                <div>
                    <Button
                        size="sm"
                        color="link-color"
                        iconLeading={Users01}
                        onClick={() => {
                            setGruposAbertos(true);
                            grupos.refetch();
                        }}
                        isLoading={grupos.isFetching}
                        isDisabled={!detalhe.enabled || isSaving}
                    >
                        Listar grupos
                    </Button>
                    {gruposAbertos && !grupos.isFetching && (grupos.data?.length ?? 0) === 0 && (
                        <p className="mt-1 text-xs text-tertiary">
                            Nenhum grupo encontrado. Confira se o número está pareado e participa de algum grupo.
                        </p>
                    )}
                </div>
            </div>

            <fieldset className="grid grid-cols-1 gap-3 sm:grid-cols-3">
                <legend className="mb-1 text-sm font-medium text-secondary">Ritmo de envio</legend>
                <Input
                    label="Espera mínima (ms)"
                    type="number"
                    value={String(numero(config, "delayMinMs", 2000))}
                    onChange={(v) => onConfig("delayMinMs", Number(v) || 0)}
                    isDisabled={isSaving}
                />
                <Input
                    label="Espera máxima (ms)"
                    type="number"
                    value={String(numero(config, "delayMaxMs", 4000))}
                    onChange={(v) => onConfig("delayMaxMs", Number(v) || 0)}
                    isDisabled={isSaving}
                />
                <Input
                    label="Máximo por minuto"
                    type="number"
                    value={String(numero(config, "maxPorMinuto", 20))}
                    onChange={(v) => onConfig("maxPorMinuto", Number(v) || 0)}
                    isDisabled={isSaving}
                    hint="20 é o limite seguro."
                />
            </fieldset>

            {webhookUrl && (
                <section className="flex flex-col gap-2" aria-label="Webhook de entrada">
                    <h3 className="text-sm font-medium text-secondary">URL do webhook (respostas do cliente)</h3>
                    <p className="text-xs text-tertiary">Cole esta URL no painel da uazapi, nos eventos de mensagem recebida.</p>
                    <p className="rounded-lg bg-secondary px-3 py-2 font-mono text-xs break-all text-secondary">{webhookUrl}</p>
                    <div className="flex flex-wrap gap-2">
                        <Button size="sm" color="secondary" iconLeading={Copy01} onClick={() => copiar(webhookUrl, "URL")} className="min-h-11">
                            Copiar URL
                        </Button>
                        <Button
                            size="sm"
                            color="link-destructive"
                            onClick={() => rotacionar.mutate()}
                            isLoading={rotacionar.isPending}
                            isDisabled={isSaving}
                        >
                            Gerar nova URL
                        </Button>
                    </div>
                </section>
            )}
        </div>
    );
}
