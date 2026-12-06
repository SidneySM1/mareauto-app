// /p/optout/:token · Preferências de mensagens (TELAS §3.32; API §4.1). Página pública, sem sessão,
// aberta pelo link {{link.optout}} que vai em toda mensagem de marketing. Precisa funcionar dentro do
// WebView do WhatsApp: mobile-first, alvos grandes, nada de hover, nenhum script além do necessário.
//
// O transacional pode ser desligado, mas com aviso claro de que é ele que avisa o cliente sobre o
// próprio carro — e dá para voltar atrás na mesma tela, antes e depois de salvar.
import { useEffect, useState } from "react";
import { useParams } from "react-router";
import { useMutation, useQuery } from "@tanstack/react-query";
import { AlertTriangle, CheckCircle } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { Toggle } from "@/components/base/toggle/toggle";
import { ApiError, errorMessage } from "@/lib/api";
import { clientesApi } from "@/lib/api/clientes";
import { CONSENT_PURPOSE_HINTS, CONSENT_PURPOSE_LABELS } from "@/lib/labels/clientes";
import { SkeletonCard } from "@/components/shared/skeleton-card";

export default function OptOutPage() {
    const { token = "" } = useParams();

    const consulta = useQuery({
        queryKey: ["public-optout", token],
        queryFn: () => clientesApi.optOut.obter(token),
        enabled: !!token,
        retry: false,
    });

    const [marketing, setMarketing] = useState(true);
    const [transacional, setTransacional] = useState(true);
    const [salvo, setSalvo] = useState(false);

    // Os toggles começam no estado real do cliente, não num padrão: ele vê o que está valendo hoje.
    useEffect(() => {
        if (consulta.data) {
            setMarketing(consulta.data.marketingAtivo);
            setTransacional(consulta.data.transacionalAtivo);
        }
    }, [consulta.data]);

    const salvar = useMutation({
        mutationFn: () => clientesApi.optOut.salvar(token, { marketing, transacional }),
        onSuccess: (resposta) => {
            setMarketing(resposta.marketingAtivo);
            setTransacional(resposta.transacionalAtivo);
            setSalvo(true);
        },
    });

    const oficina = consulta.data?.oficina;
    const alterado = !!consulta.data && (marketing !== consulta.data.marketingAtivo || transacional !== consulta.data.transacionalAtivo);

    return (
        <main className="min-h-dvh bg-secondary px-4 py-8">
            <div className="mx-auto flex w-full max-w-md flex-col gap-6">
                <header className="flex flex-col items-center gap-3 text-center">
                    {oficina?.logoUrl ? (
                        <img src={oficina.logoUrl} alt={oficina.nome} className="h-12 w-auto object-contain" />
                    ) : (
                        <span className="text-lg font-semibold text-primary">{oficina?.nome ?? "Maré Auto"}</span>
                    )}
                    <div className="flex flex-col gap-1">
                        <h1 className="text-xl font-semibold text-primary">Preferências de mensagens</h1>
                        {consulta.data && (
                            <p className="text-sm text-tertiary">
                                Olá, {consulta.data.cliente.primeiroNome}. Escolha o que você quer receber da {consulta.data.oficina.nome}.
                            </p>
                        )}
                    </div>
                </header>

                {consulta.isLoading && <SkeletonCard lines={3} buttons={1} />}

                {consulta.isError && (
                    <section className="flex flex-col items-center gap-3 rounded-2xl bg-primary p-6 text-center shadow-xs">
                        <AlertTriangle className="size-8 text-fg-warning-primary" />
                        <h2 className="text-md font-semibold text-primary">Este link não funciona mais</h2>
                        <p className="text-sm text-tertiary">
                            {consulta.error instanceof ApiError && consulta.error.status === 404
                                ? "O link pode ter expirado ou sido substituído. Peça um novo para a oficina."
                                : errorMessage(consulta.error, "Tente de novo em instantes.")}
                        </p>
                    </section>
                )}

                {consulta.data && (
                    <section className="flex flex-col gap-4 rounded-2xl bg-primary p-5 shadow-xs">
                        <div className="flex flex-col gap-4">
                            <Toggle
                                size="md"
                                label={CONSENT_PURPOSE_LABELS.Marketing}
                                hint={CONSENT_PURPOSE_HINTS.Marketing}
                                isSelected={marketing}
                                isDisabled={salvar.isPending}
                                onChange={(v) => {
                                    setMarketing(v);
                                    setSalvo(false);
                                }}
                                className="w-full"
                            />

                            <div className="border-t border-secondary pt-4">
                                <Toggle
                                    size="md"
                                    label={CONSENT_PURPOSE_LABELS.Transactional}
                                    hint={CONSENT_PURPOSE_HINTS.Transactional}
                                    isSelected={transacional}
                                    isDisabled={salvar.isPending}
                                    onChange={(v) => {
                                        setTransacional(v);
                                        setSalvo(false);
                                    }}
                                    className="w-full"
                                />
                                {!transacional && (
                                    <p className="mt-2 flex items-start gap-2 rounded-lg bg-warning-primary p-3 text-sm text-warning-primary">
                                        <AlertTriangle className="mt-0.5 size-4 shrink-0" />
                                        Sem estes avisos você não vai saber quando o orçamento sair nem quando o carro ficar pronto. A oficina vai
                                        precisar te ligar.
                                    </p>
                                )}
                            </div>
                        </div>

                        <Button
                            size="lg"
                            className="min-h-12 w-full"
                            onClick={() => salvar.mutate()}
                            isLoading={salvar.isPending}
                            showTextWhileLoading
                            isDisabled={!alterado && salvo}
                        >
                            Salvar preferências
                        </Button>

                        {salvo && !alterado && (
                            <p className="flex items-center justify-center gap-2 text-sm font-medium text-success-primary" role="status">
                                <CheckCircle className="size-4" />
                                Tudo certo. Dá para mudar quando quiser, neste mesmo link.
                            </p>
                        )}

                        {salvar.isError && (
                            <p role="alert" className="text-center text-sm text-error-primary">
                                {errorMessage(salvar.error, "Não deu para salvar. Tente de novo.")}
                            </p>
                        )}
                    </section>
                )}

                {oficina?.telefone && (
                    <footer className="text-center text-sm text-tertiary">
                        Precisa falar com a gente?{" "}
                        <a href={`https://wa.me/${oficina.telefone}`} className="font-semibold text-brand-secondary" target="_blank" rel="noreferrer">
                            Fale com a {oficina.nome}
                        </a>
                    </footer>
                )}
            </div>
        </main>
    );
}
