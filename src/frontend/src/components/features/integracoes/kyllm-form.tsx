// Formulário do card IA (KyLLM) — TELAS §3.28, IA.md §0.
// URL base, chave (com selo teste/produção), modelo padrão e avançado, toggle por caso de uso,
// botão Testar mostrando latência/tokens, painel de uso 7/30 dias e o aviso de crédito esgotado.
import { useState } from "react";
import { CpuChip01, PlayCircle } from "@untitledui/icons";
import { useMutation, useQuery } from "@tanstack/react-query";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Toggle } from "@/components/base/toggle/toggle";
import { errorMessage } from "@/lib/api";
import { integracoesApi, integracoesKeys, type TesteIaResultado } from "@/lib/api/integracoes";
import { useAuth } from "@/lib/auth";
import { AI_USO_LABELS } from "@/lib/labels/integracoes";
import { notify } from "@/lib/notify";
import { cx } from "@/utils/cx";
import { type IntegrationFormProps, extraTexto, texto, usos } from "./form-contract";
import { SecretInput } from "./secret-input";

const BASE_URL_PADRAO = "https://tubzywibnielhcjeswww.supabase.co/functions/v1/kyllm/v1";

/** Ordem dos toggles: do que mais aparece para o que menos aparece. */
const USOS = ["radar", "diagnostico", "orcamento", "mensagens", "pesquisa", "plano"] as const;

export function KyLlmForm({ detalhe, config, segredos, limpar, onConfig, onSegredo, onLimpar, isSaving }: IntegrationFormProps) {
    const { tenant } = useAuth();
    const tenantId = tenant?.id ?? null;
    const [periodo, setPeriodo] = useState<"7d" | "30d">("7d");
    const [resultado, setResultado] = useState<TesteIaResultado | null>(null);

    const ligados = usos(config);
    const indisponivelAte = extraTexto(detalhe, "unavailableUntil");

    const uso = useQuery({
        queryKey: integracoesKeys.usoIa(tenantId, periodo),
        queryFn: () => integracoesApi.usoIa(periodo),
        staleTime: 60_000,
    });

    const testar = useMutation({
        mutationFn: () => integracoesApi.testarIa(),
        onSuccess: (r) => {
            setResultado(r);
            if (r.ok) notify.success("IA respondeu", r.detalhe ?? undefined);
            else notify.warning("IA não respondeu", r.detalhe ?? undefined);
        },
        onError: (erro) => notify.warning("Não deu para testar a IA", errorMessage(erro)),
    });

    // A chave digitada agora manda no selo; sem digitar, o selo vem do que está gravado.
    const chaveDigitada = segredos.apiKey ?? "";
    const selo = chaveDigitada
        ? chaveDigitada.startsWith("kyllm_test_")
            ? "teste"
            : "producao"
        : detalhe.segredos.apiKey?.configurado
          ? "gravada"
          : null;

    return (
        <div className="flex flex-col gap-5">
            {indisponivelAte && (
                <p className="rounded-lg bg-warning-primary px-3 py-2 text-sm text-warning-primary">
                    IA marcada como indisponível até {new Date(indisponivelAte).toLocaleString("pt-BR")}. Nesse período tudo funciona por
                    regras, sem IA. Verifique créditos ou chave.
                </p>
            )}

            <Input
                label="URL base"
                placeholder={BASE_URL_PADRAO}
                value={texto(config, "baseUrl")}
                onChange={(v) => onConfig("baseUrl", v)}
                isDisabled={isSaving}
                hint="Em branco usa o endereço padrão do KyLLM."
            />

            <div className="flex flex-col gap-2">
                <SecretInput
                    label="Chave da API"
                    campo="apiKey"
                    resumo={detalhe.segredos.apiKey}
                    valor={chaveDigitada}
                    marcadoParaLimpar={limpar.includes("apiKey")}
                    onChange={(v) => onSegredo("apiKey", v)}
                    onLimpar={(v) => onLimpar("apiKey", v)}
                    isDisabled={isSaving}
                />
                {selo && (
                    <span
                        className={cx(
                            "w-max rounded-full px-2.5 py-1 text-xs font-medium ring-1 ring-inset",
                            selo === "teste"
                                ? "bg-warning-primary text-warning-primary ring-warning"
                                : "bg-success-primary text-success-primary ring-secondary",
                        )}
                    >
                        {selo === "teste"
                            ? "Chave de teste · respostas fixas, sem consumir crédito"
                            : selo === "producao"
                              ? "Chave de produção"
                              : "Chave gravada"}
                    </span>
                )}
            </div>

            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                <Input
                    label="Modelo padrão"
                    value={texto(config, "modeloPadrao") || "kyllm-rapido"}
                    onChange={(v) => onConfig("modeloPadrao", v)}
                    isDisabled={isSaving}
                />
                <Input
                    label="Modelo avançado"
                    value={texto(config, "modeloAvancado") || "kyllm-avancado"}
                    onChange={(v) => onConfig("modeloAvancado", v)}
                    isDisabled={isSaving}
                />
            </div>

            <fieldset className="flex flex-col gap-3">
                <legend className="text-sm font-medium text-secondary">Onde usar a IA</legend>
                <p className="text-xs text-tertiary">Desligado não chama a IA: a tela usa o caminho por regras, sem erro para o usuário.</p>
                {USOS.map((chave) => (
                    <Toggle
                        key={chave}
                        size="sm"
                        label={AI_USO_LABELS[chave]}
                        isSelected={ligados[chave] ?? (chave !== "plano")}
                        isDisabled={isSaving}
                        onChange={(v) => onConfig("usos", { ...ligados, [chave]: v })}
                    />
                ))}
            </fieldset>

            <section className="flex flex-col gap-3 rounded-lg bg-secondary p-3" aria-label="Teste da IA">
                <Button
                    size="sm"
                    color="secondary"
                    iconLeading={PlayCircle}
                    onClick={() => testar.mutate()}
                    isLoading={testar.isPending}
                    isDisabled={isSaving}
                    className="min-h-11 w-max"
                >
                    Testar agora
                </Button>
                {resultado && (
                    <dl className="grid grid-cols-2 gap-x-4 gap-y-1 text-xs sm:grid-cols-4">
                        <div>
                            <dt className="text-tertiary">Resultado</dt>
                            <dd className={cx("font-medium", resultado.ok ? "text-success-primary" : "text-error-primary")}>
                                {resultado.ok ? "Respondeu" : "Falhou"}
                            </dd>
                        </div>
                        <div>
                            <dt className="text-tertiary">Latência</dt>
                            <dd className="font-medium text-primary">{resultado.latenciaMs} ms</dd>
                        </div>
                        <div>
                            <dt className="text-tertiary">Tokens</dt>
                            <dd className="font-medium text-primary">{resultado.tokens}</dd>
                        </div>
                        <div>
                            <dt className="text-tertiary">Modelo</dt>
                            <dd className="font-medium text-primary">{resultado.modelo}</dd>
                        </div>
                        {resultado.detalhe && (
                            <div className="col-span-2 sm:col-span-4">
                                <dt className="sr-only">Detalhe</dt>
                                <dd className="text-tertiary">{resultado.detalhe}</dd>
                            </div>
                        )}
                    </dl>
                )}
            </section>

            <section className="flex flex-col gap-2" aria-label="Uso da IA">
                <div className="flex items-center justify-between gap-2">
                    <h3 className="text-sm font-medium text-secondary">Uso</h3>
                    <div className="flex gap-1">
                        {(["7d", "30d"] as const).map((p) => (
                            <Button
                                key={p}
                                size="sm"
                                color={periodo === p ? "secondary" : "tertiary"}
                                onClick={() => setPeriodo(p)}
                                className="min-h-11"
                            >
                                {p === "7d" ? "7 dias" : "30 dias"}
                            </Button>
                        ))}
                    </div>
                </div>

                {uso.isLoading ? (
                    <div className="h-16 animate-pulse rounded-lg bg-secondary" aria-hidden="true" />
                ) : uso.data && uso.data.chamadas > 0 ? (
                    <>
                        <dl className="grid grid-cols-2 gap-2 sm:grid-cols-4">
                            {[
                                ["Chamadas", uso.data.chamadas.toLocaleString("pt-BR")],
                                ["Tokens", uso.data.tokens.toLocaleString("pt-BR")],
                                ["Sem IA (regras)", uso.data.fallbacks.toLocaleString("pt-BR")],
                                ["Erros", uso.data.erros.toLocaleString("pt-BR")],
                            ].map(([rotulo, valor]) => (
                                <div key={rotulo} className="rounded-lg bg-secondary px-3 py-2">
                                    <dt className="text-xs text-tertiary">{rotulo}</dt>
                                    <dd className="text-md font-semibold text-primary">{valor}</dd>
                                </div>
                            ))}
                        </dl>
                        <ul className="flex flex-col gap-1">
                            {uso.data.porCaso.map((caso) => (
                                <li key={caso.caso} className="flex items-center justify-between gap-2 text-xs">
                                    <span className="text-secondary">{caso.rotulo}</span>
                                    <span className="text-tertiary">
                                        {caso.chamadas} {caso.chamadas === 1 ? "chamada" : "chamadas"} · {caso.tokens.toLocaleString("pt-BR")} tokens
                                    </span>
                                </li>
                            ))}
                        </ul>
                    </>
                ) : (
                    <p className="flex items-center gap-2 text-xs text-tertiary">
                        <CpuChip01 aria-hidden="true" className="size-4" />
                        Nenhuma chamada de IA neste período.
                    </p>
                )}
            </section>
        </div>
    );
}
