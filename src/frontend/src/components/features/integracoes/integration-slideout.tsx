// Slideout de configuração de uma integração (TELAS §3.28): carrega o detalhe, guarda o rascunho
// (config + segredos digitados + segredos a apagar) e manda tudo num PUT só, com Salvar e Testar
// fixos no rodapé — no celular eles ficam colados embaixo.
//
// Decisão que evita o erro clássico: o rascunho de segredo começa SEMPRE vazio. O servidor nunca
// devolve o valor gravado, e mandar vazio significa "mantenha" — então o usuário pode salvar uma
// mudança de URL sem reconfigurar o token.
import { useEffect, useMemo, useState } from "react";
import { PlayCircle } from "@untitledui/icons";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Button } from "@/components/base/buttons/button";
import { Toggle } from "@/components/base/toggle/toggle";
import { Drawer } from "@/components/application/drawer/drawer";
import { ErrorState } from "@/components/shared/error-state";
import { SkeletonCard } from "@/components/shared/skeleton-card";
import { ApiError, errorMessage } from "@/lib/api";
import {
    type IntegracaoConfig,
    type IntegracaoDetalhe,
    type IntegrationProvider,
    integracoesApi,
    integracoesKeys,
} from "@/lib/api/integracoes";
import { useAuth } from "@/lib/auth";
import { AVISO_EM_BREVE } from "@/lib/labels/integracoes";
import { notify } from "@/lib/notify";
import { EmailForm } from "./email-form";
import { FipeCard } from "./fipe-card";
import type { IntegrationFormProps } from "./form-contract";
import { ImagesCard } from "./images-card";
import { KyLlmForm } from "./kyllm-form";
import { PixForm } from "./pix-form";
import { PlateForm } from "./plate-form";
import { StorageForm } from "./storage-form";
import { UazapiForm } from "./uazapi-form";
import { WebhooksForm } from "./webhooks-form";

/** Qual formulário cada provedor usa. Cards "em breve" não têm formulário. */
const FORMULARIOS: Partial<Record<IntegrationProvider, (props: IntegrationFormProps) => React.ReactElement>> = {
    uazapi: UazapiForm,
    kyllm: KyLlmForm,
    plate: PlateForm,
    fipe: FipeCard,
    images: ImagesCard,
    pix: PixForm,
    storage: StorageForm,
    email: EmailForm,
    webhooks: WebhooksForm,
};

export interface IntegrationSlideoutProps {
    provider: IntegrationProvider | null;
    onClose: () => void;
    podeEditar: boolean;
    podeTestar: boolean;
}

export function IntegrationSlideout({ provider, onClose, podeEditar, podeTestar }: IntegrationSlideoutProps) {
    const { tenant } = useAuth();
    const tenantId = tenant?.id ?? null;
    const queryClient = useQueryClient();

    const [enabled, setEnabled] = useState<boolean | null>(null);
    const [config, setConfig] = useState<IntegracaoConfig>({});
    const [segredos, setSegredos] = useState<Record<string, string>>({});
    const [limpar, setLimpar] = useState<string[]>([]);
    const [erroDeCampo, setErroDeCampo] = useState<Record<string, string> | null>(null);

    const detalhe = useQuery({
        queryKey: integracoesKeys.detalhe(tenantId, provider ?? "uazapi"),
        queryFn: () => integracoesApi.obter(provider!),
        enabled: provider !== null,
    });

    // Ao abrir (ou ao trocar de provedor) o rascunho volta ao que está salvo; segredos sempre vazios.
    useEffect(() => {
        if (!detalhe.data) return;
        setEnabled(detalhe.data.enabled);
        setConfig({ ...detalhe.data.config });
        setSegredos({});
        setLimpar([]);
        setErroDeCampo(null);
    }, [detalhe.data]);

    const salvar = useMutation({
        mutationFn: () =>
            integracoesApi.salvar(provider!, {
                enabled: enabled ?? undefined,
                config,
                // Só manda o que foi digitado: campo vazio não entra no corpo.
                segredos: Object.fromEntries(Object.entries(segredos).filter(([, v]) => v.trim().length > 0)),
                limparSegredos: limpar.length > 0 ? limpar : undefined,
            }),
        onSuccess: (resposta: IntegracaoDetalhe) => {
            setErroDeCampo(null);
            queryClient.setQueryData(integracoesKeys.detalhe(tenantId, resposta.provider), resposta);
            queryClient.invalidateQueries({ queryKey: integracoesKeys.lista(tenantId) });
            queryClient.invalidateQueries({ queryKey: integracoesKeys.statusWhatsApp(tenantId) });

            if (resposta.teste && !resposta.teste.ok) {
                notify.warning(`${resposta.rotulo} salva, mas o teste falhou`, resposta.teste.detalhe ?? undefined);
            } else {
                notify.success(`${resposta.rotulo} salva`, resposta.teste?.detalhe ?? undefined);
            }
            onClose();
        },
        onError: (erro) => {
            if (erro instanceof ApiError && erro.fields) setErroDeCampo(erro.fields);
            notify.warning("Não deu para salvar", errorMessage(erro));
        },
    });

    const testar = useMutation({
        mutationFn: () => integracoesApi.testar(provider!),
        onSuccess: (r) => {
            if (r.ok) notify.success("Teste passou", r.detalhe ?? undefined);
            else notify.warning("Teste falhou", r.detalhe ?? undefined);
            queryClient.invalidateQueries({ queryKey: integracoesKeys.todas(tenantId) });
        },
        onError: (erro) => notify.warning("Não deu para testar", errorMessage(erro)),
    });

    const Formulario = provider ? FORMULARIOS[provider] : undefined;
    const emBreve = detalhe.data?.disponivel === "em_breve";

    const propsDoFormulario = useMemo<IntegrationFormProps | null>(() => {
        if (!detalhe.data) return null;
        return {
            detalhe: detalhe.data,
            config,
            segredos,
            limpar,
            isSaving: salvar.isPending,
            onConfig: (campo, valor) => setConfig((atual) => ({ ...atual, [campo]: valor })),
            onSegredo: (campo, valor) => setSegredos((atual) => ({ ...atual, [campo]: valor })),
            onLimpar: (campo, marcar) =>
                setLimpar((atual) => (marcar ? [...new Set([...atual, campo])] : atual.filter((c) => c !== campo))),
        };
    }, [detalhe.data, config, segredos, limpar, salvar.isPending]);

    return (
        <Drawer
            isOpen={provider !== null}
            onClose={onClose}
            isDismissable={!salvar.isPending}
            title={detalhe.data?.rotulo ?? "Integração"}
            subtitle={detalhe.data?.hint}
            footer={
                detalhe.data && !emBreve ? (
                    <div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
                        <Button size="lg" color="tertiary" onClick={onClose} isDisabled={salvar.isPending} className="min-h-11">
                            Cancelar
                        </Button>
                        {podeTestar && (
                            <Button
                                size="lg"
                                color="secondary"
                                iconLeading={PlayCircle}
                                onClick={() => testar.mutate()}
                                isLoading={testar.isPending}
                                isDisabled={salvar.isPending || !detalhe.data.enabled}
                                className="min-h-11"
                            >
                                Testar
                            </Button>
                        )}
                        <Button
                            size="lg"
                            color="primary"
                            onClick={() => salvar.mutate()}
                            isLoading={salvar.isPending}
                            isDisabled={!podeEditar}
                            className="min-h-11"
                        >
                            Salvar
                        </Button>
                    </div>
                ) : undefined
            }
        >
            {detalhe.isLoading ? (
                <SkeletonCard lines={6} />
            ) : detalhe.isError ? (
                <ErrorState error={detalhe.error} onRetry={() => detalhe.refetch()} />
            ) : detalhe.data && propsDoFormulario ? (
                <div className="flex flex-col gap-5">
                    {emBreve ? (
                        <p className="rounded-lg bg-secondary px-3 py-2 text-sm text-secondary">{AVISO_EM_BREVE}</p>
                    ) : (
                        <>
                            <Toggle
                                size="md"
                                label={`Usar ${detalhe.data.rotulo}`}
                                isSelected={enabled ?? detalhe.data.enabled}
                                isDisabled={!podeEditar || salvar.isPending}
                                onChange={setEnabled}
                            />

                            {erroDeCampo && (
                                <ul className="flex flex-col gap-1 rounded-lg bg-error-primary px-3 py-2 text-sm text-error-primary">
                                    {Object.entries(erroDeCampo).map(([campo, mensagem]) => (
                                        <li key={campo}>{mensagem}</li>
                                    ))}
                                </ul>
                            )}

                            {Formulario ? (
                                <Formulario {...propsDoFormulario} />
                            ) : (
                                <p className="text-sm text-tertiary">Esta integração não tem campos para configurar.</p>
                            )}
                        </>
                    )}
                </div>
            ) : null}
        </Drawer>
    );
}
