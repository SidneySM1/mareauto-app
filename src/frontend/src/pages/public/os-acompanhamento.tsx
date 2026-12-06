// /p/os/:token · Acompanhamento do serviço (TELAS §3.32, OS-13). Página PÚBLICA: sem sessão, aberta
// pelo link que vai no WhatsApp. Precisa funcionar no WebView do WhatsApp — mobile-first, alvos
// grandes, nada que dependa de hover, sem pedir permissão de nada.
//
// Inclui a seção "Assinar termo de entrega" quando a oficina pediu a assinatura pelo celular
// (`entrega.aguardandoAssinatura`): termo, itens executados, garantias, km de saída, assinatura e
// `POST /api/public/os/{token}/entrega/aceite`. Depois disso a oficina conclui a entrega.
import type { ReactNode } from "react";
import { useEffect, useState } from "react";
import { useParams } from "react-router";
import { useMutation, useQuery } from "@tanstack/react-query";
import { AlertTriangle, CheckCircle, MessageChatCircle, Printer, ShieldTick } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Checkbox } from "@/components/base/checkbox/checkbox";
import { Input } from "@/components/base/input/input";
import { KmInput } from "@/components/shared/km-input";
import { PhotoLightbox, type LightboxPhoto } from "@/components/shared/photo-lightbox";
import { PlateBadge } from "@/components/shared/plate-badge";
import { SignaturePad } from "@/components/shared/signature-pad";
import { SkeletonCard } from "@/components/shared/skeleton-card";
import { StatusStepper } from "@/components/shared/status-stepper";
import { ApiError, errorMessage } from "@/lib/api";
import { osApi, osKeys } from "@/lib/api/os";
import { STATUS_PUBLICO_HINTS, kmLabel, moneyLabel } from "@/lib/labels/os";
import { notify } from "@/lib/notify";

export default function PublicOsAcompanhamentoPage() {
    const { token = "" } = useParams();
    const [foto, setFoto] = useState<number | null>(null);
    const [km, setKm] = useState<number | null>(null);
    const [kmEnviado, setKmEnviado] = useState(false);

    const consulta = useQuery({
        queryKey: osKeys.publico(token),
        queryFn: () => osApi.publico.obter(token),
        enabled: !!token,
        retry: false,
        // O cliente deixa a aba aberta esperando notícia: atualiza de minuto em minuto.
        refetchInterval: 60_000,
    });

    const atualizarKm = useMutation({
        mutationFn: () => osApi.publico.atualizarKm(token, km!),
        onSuccess: (resposta) => {
            setKmEnviado(true);
            notify.success("Obrigado!", resposta.aviso ?? "Km atualizado.");
        },
        onError: (e) => notify.error("Não deu para registrar", errorMessage(e)),
    });

    if (consulta.isLoading)
        return (
            <Casca>
                <SkeletonCard lines={5} media="top" />
            </Casca>
        );

    if (consulta.isError) {
        const erro = consulta.error instanceof ApiError ? consulta.error : null;
        const expirado = erro?.status === 410;
        const dados = erro?.data as { oficina?: string; telefone?: string } | undefined;
        return (
            <Casca>
                <div className="flex flex-col items-center gap-3 rounded-2xl bg-primary p-6 text-center ring-1 ring-secondary ring-inset">
                    <AlertTriangle className="size-8 text-fg-warning-primary" />
                    <h1 className="text-xl font-semibold text-primary">{expirado ? "Este link expirou" : "Link não encontrado"}</h1>
                    <p className="text-md text-tertiary">
                        {expirado
                            ? `Fale com ${dados?.oficina ?? "a oficina"} para receber um link novo.`
                            : "Confira o link que você recebeu ou fale com a oficina."}
                    </p>
                    {dados?.telefone && (
                        <Button size="xl" className="min-h-14 w-full" href={`https://wa.me/${dados.telefone}`}>
                            Falar com a oficina
                        </Button>
                    )}
                </div>
            </Casca>
        );
    }

    const dados = consulta.data!;
    const { oficina, os, veiculo, fotos, itensAprovados, orcamento, garantias, entrega, pesquisa, podeAtualizarKm, optoutLink } = dados;

    const lightbox: LightboxPhoto[] = fotos.map((f, i) => ({ id: `${i}`, url: f.url, legenda: f.legenda, contexto: null }));
    const datas = Object.fromEntries(os.etapas.filter((e) => e.em).map((e) => [e.status, e.em])) as Record<string, string>;

    return (
        <Casca oficina={oficina}>
            {/* Status em linguagem de cliente */}
            <section className="flex flex-col gap-3 rounded-2xl bg-primary p-4 ring-1 ring-secondary ring-inset">
                <div className="flex items-start justify-between gap-2">
                    <div className="flex flex-col gap-0.5">
                        <span className="text-xs text-tertiary tabular-nums">OS #{os.numero}</span>
                        <h1 className="text-xl font-semibold text-primary">{os.statusRotulo}</h1>
                        <p className="text-md text-tertiary">{STATUS_PUBLICO_HINTS[os.status]}</p>
                    </div>
                    <PlateBadge plate={veiculo.placa} format={veiculo.formatoPlaca} size="sm" />
                </div>

                {os.previsao && (
                    <p className="rounded-lg bg-secondary px-3 py-2 text-sm text-secondary">
                        Previsão: {new Date(os.previsao).toLocaleString("pt-BR", { day: "2-digit", month: "2-digit", hour: "2-digit", minute: "2-digit" })}
                    </p>
                )}

                <StatusStepper status={os.status} vertical publico datas={datas} />
            </section>

            {/* Veículo */}
            <section className="flex items-center gap-3 rounded-2xl bg-primary p-4 ring-1 ring-secondary ring-inset">
                {veiculo.imagemUrl && (
                    <img src={veiculo.imagemUrl} alt="" loading="lazy" className="h-16 w-24 shrink-0 rounded-lg object-cover" />
                )}
                <div className="flex min-w-0 flex-col">
                    <span className="truncate font-semibold text-primary">
                        {veiculo.marca} {veiculo.familia}
                    </span>
                    <span className="truncate text-sm text-tertiary">{veiculo.modelo}</span>
                    {os.kmEntrada !== null && <span className="text-sm text-tertiary">Entrou com {kmLabel(os.kmEntrada)}</span>}
                </div>
            </section>

            {/* Fotos */}
            {fotos.length > 0 && (
                <section className="flex flex-col gap-2">
                    <h2 className="text-md font-semibold text-primary">Fotos do seu carro</h2>
                    <div className="-mx-4 flex snap-x snap-mandatory gap-2 overflow-x-auto px-4">
                        {fotos.map((f, i) => (
                            <button
                                key={`${f.url}-${i}`}
                                type="button"
                                onClick={() => setFoto(i)}
                                className="w-40 shrink-0 snap-start overflow-hidden rounded-xl outline-focus-ring focus-visible:outline-2"
                            >
                                <img src={f.url} alt={f.legenda ?? "Foto do veículo"} loading="lazy" className="aspect-4/3 w-full object-cover" />
                            </button>
                        ))}
                    </div>
                </section>
            )}

            {/* Orçamento para aprovar */}
            {orcamento?.linkAprovacao && (
                <section className="flex flex-col gap-2 rounded-2xl bg-brand-primary p-4">
                    <h2 className="text-md font-semibold text-primary">Tem um orçamento esperando você</h2>
                    <p className="text-sm text-secondary">Veja o que o carro precisa e autorize só o que quiser.</p>
                    <Button size="xl" className="min-h-14" href={orcamento.linkAprovacao}>
                        Ver e aprovar orçamento
                    </Button>
                </section>
            )}

            {/* Itens aprovados */}
            {itensAprovados.length > 0 && (
                <section className="flex flex-col gap-2 rounded-2xl bg-primary p-4 ring-1 ring-secondary ring-inset">
                    <h2 className="text-md font-semibold text-primary">Serviços autorizados</h2>
                    <ul className="flex flex-col gap-1 text-sm">
                        {itensAprovados.map((item, i) => (
                            <li key={`${item.descricao}-${i}`} className="flex items-baseline justify-between gap-3">
                                <span className="text-secondary">
                                    {item.quantidade > 1 ? `${item.quantidade}× ` : ""}
                                    {item.descricao}
                                </span>
                                {item.valorTotal !== null && <span className="shrink-0 text-tertiary tabular-nums">{moneyLabel(item.valorTotal)}</span>}
                            </li>
                        ))}
                    </ul>
                </section>
            )}

            {/* Assinatura do termo de entrega */}
            {entrega?.aguardandoAssinatura && !entrega.assinadoEm && <AssinarEntrega token={token} nomeSugerido={null} />}
            {entrega?.assinadoEm && (
                <section className="flex items-start gap-2 rounded-2xl bg-success-primary p-4">
                    <CheckCircle className="mt-0.5 size-5 shrink-0 text-fg-success-primary" />
                    <p className="text-sm text-secondary">
                        Termo assinado em {new Date(entrega.assinadoEm).toLocaleString("pt-BR")} — a oficina vai concluir a entrega.
                    </p>
                </section>
            )}

            {/* Garantias */}
            {garantias.length > 0 && (
                <section className="flex flex-col gap-2 rounded-2xl bg-primary p-4 ring-1 ring-secondary ring-inset">
                    <h2 className="flex items-center gap-2 text-md font-semibold text-primary">
                        <ShieldTick className="size-4 shrink-0 text-fg-success-primary" />
                        Suas garantias
                    </h2>
                    <ul className="flex flex-col gap-1 text-sm text-secondary">
                        {garantias.map((g, i) => (
                            <li key={`${g.descricao}-${i}`}>
                                {g.descricao} · até {g.ate ? new Date(g.ate).toLocaleDateString("pt-BR") : "—"}
                                {g.ateKm ? ` ou ${kmLabel(g.ateKm)}` : ""}
                            </li>
                        ))}
                    </ul>
                </section>
            )}

            {/* Atualizar km */}
            {podeAtualizarKm && !kmEnviado && (
                <section className="flex flex-col gap-3 rounded-2xl bg-primary p-4 ring-1 ring-secondary ring-inset">
                    <h2 className="text-md font-semibold text-primary">Quantos km o carro está hoje?</h2>
                    <p className="text-sm text-tertiary">Ajuda a avisar você na hora certa das próximas manutenções.</p>
                    <KmInput value={km} onChange={setKm} label="Km atual" size="lg" />
                    <Button size="xl" className="min-h-14" isDisabled={!km} isLoading={atualizarKm.isPending} onClick={() => atualizarKm.mutate()}>
                        Enviar
                    </Button>
                </section>
            )}

            {/* Pesquisa */}
            {pesquisa?.link && (
                <section className="flex flex-col gap-2 rounded-2xl bg-primary p-4 ring-1 ring-secondary ring-inset">
                    <h2 className="text-md font-semibold text-primary">Como foi o atendimento?</h2>
                    <Button size="xl" color="secondary" className="min-h-14" href={pesquisa.link}>
                        Responder em 10 segundos
                    </Button>
                </section>
            )}

            {/* Rodapé de ações */}
            <section className="flex flex-col gap-2">
                {oficina.telefone && (
                    <Button size="xl" className="min-h-14" iconLeading={MessageChatCircle} href={`https://wa.me/${oficina.telefone}`}>
                        Falar com a oficina
                    </Button>
                )}
                <Button size="lg" color="secondary" className="min-h-12" iconLeading={Printer} href={`/p/os/${token}/imprimir`}>
                    Imprimir
                </Button>
                {optoutLink && (
                    <Button size="md" color="link-gray" className="min-h-11" href={optoutLink}>
                        Não quero receber mensagens
                    </Button>
                )}
            </section>

            <PhotoLightbox photos={lightbox} index={foto} onIndexChange={setFoto} />
        </Casca>
    );
}

/** "Assinar termo de entrega" — só aparece quando a oficina pediu a assinatura pelo celular. */
function AssinarEntrega({ token, nomeSugerido }: { token: string; nomeSugerido: string | null }) {
    const [nome, setNome] = useState(nomeSugerido ?? "");
    const [assinatura, setAssinatura] = useState<string | null>(null);
    const [aceitou, setAceitou] = useState(false);
    const [assinadoEm, setAssinadoEm] = useState<string | null>(null);
    const [erro, setErro] = useState<string | null>(null);

    const termo = useQuery({
        queryKey: osKeys.publicoEntrega(token),
        queryFn: () => osApi.publico.termoDeEntrega(token),
        enabled: !!token,
        retry: false,
    });

    useEffect(() => {
        if (termo.data?.nomeSugerido && !nome) setNome(termo.data.nomeSugerido);
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [termo.data]);

    const assinar = useMutation({
        mutationFn: () => osApi.publico.assinarEntrega(token, { nome: nome.trim(), assinaturaBase64: assinatura, aceiteTermo: true }),
        onSuccess: (resposta) => setAssinadoEm(resposta.aceitoEm),
        onError: (e) => {
            if (e instanceof ApiError && e.code === "entrega_ja_assinada") {
                setAssinadoEm(new Date().toISOString());
                return;
            }
            setErro(errorMessage(e, "Não deu para registrar a assinatura. Tente de novo."));
        },
    });

    if (assinadoEm)
        return (
            <section className="flex items-start gap-2 rounded-2xl bg-success-primary p-4">
                <CheckCircle className="mt-0.5 size-5 shrink-0 text-fg-success-primary" />
                <p className="text-sm text-secondary">
                    Termo assinado em {new Date(assinadoEm).toLocaleString("pt-BR")} — a oficina vai concluir a entrega.
                </p>
            </section>
        );

    if (termo.isError) return null;

    return (
        <section className="flex flex-col gap-3 rounded-2xl bg-primary p-4 ring-2 ring-brand">
            <h2 className="text-md font-semibold text-primary">Assinar termo de entrega</h2>
            <p className="text-sm text-tertiary">Assine aqui para a oficina liberar seu carro.</p>

            {termo.isLoading ? (
                <SkeletonCard lines={4} />
            ) : (
                <>
                    <div className="max-h-56 overflow-y-auto rounded-lg bg-secondary p-3 text-sm whitespace-pre-wrap text-secondary">
                        {termo.data?.termo}
                    </div>

                    {!!termo.data?.itensExecutados.length && (
                        <div className="flex flex-col gap-1">
                            <span className="text-sm font-semibold text-primary">Serviços realizados</span>
                            <ul className="list-disc pl-5 text-sm text-secondary">
                                {termo.data.itensExecutados.map((item, i) => (
                                    <li key={`${item.descricao}-${i}`}>
                                        {item.quantidade > 1 ? `${item.quantidade}× ` : ""}
                                        {item.descricao}
                                    </li>
                                ))}
                            </ul>
                        </div>
                    )}

                    {!!termo.data?.garantias.length && (
                        <div className="flex flex-col gap-1">
                            <span className="text-sm font-semibold text-primary">Garantias</span>
                            <ul className="list-disc pl-5 text-sm text-secondary">
                                {termo.data.garantias.map((g, i) => (
                                    <li key={`${g.descricao}-${i}`}>
                                        {g.descricao}
                                        {g.ate ? ` · até ${new Date(g.ate).toLocaleDateString("pt-BR")}` : ""}
                                        {g.ateKm ? ` ou ${kmLabel(g.ateKm)}` : ""}
                                    </li>
                                ))}
                            </ul>
                        </div>
                    )}

                    {!!termo.data?.ressalvas.length && (
                        <ul className="flex flex-col gap-1 rounded-lg bg-warning-primary p-3 text-sm text-warning-primary">
                            {termo.data.ressalvas.map((r) => (
                                <li key={r}>{r}</li>
                            ))}
                        </ul>
                    )}

                    {termo.data?.kmSaida !== null && termo.data?.kmSaida !== undefined && (
                        <Badge size="sm" color="gray" type="modern">
                            Km de saída: {kmLabel(termo.data.kmSaida)}
                        </Badge>
                    )}

                    <Input label="Seu nome" size="lg" isRequired maxLength={120} value={nome} onChange={(v: string) => setNome(v)} />
                    <SignaturePad fullscreen onChange={setAssinatura} label="Sua assinatura" />
                    <Checkbox size="md" label="Li e aceito o termo de entrega" isSelected={aceitou} onChange={setAceitou} />

                    {erro && (
                        <p role="alert" className="rounded-lg bg-error-primary px-3 py-2 text-sm text-error-primary">
                            {erro}
                        </p>
                    )}

                    <Button
                        size="xl"
                        className="min-h-14"
                        isDisabled={!aceitou || nome.trim().length < 2}
                        isLoading={assinar.isPending}
                        onClick={() => {
                            setErro(null);
                            assinar.mutate();
                        }}
                    >
                        Assinar
                    </Button>
                </>
            )}
        </section>
    );
}

/** Casca das páginas públicas: nome e logo da oficina no topo, largura de celular. */
function Casca({ oficina, children }: { oficina?: { nome: string; logoUrl: string | null }; children: ReactNode }) {
    return (
        <div className="min-h-dvh bg-secondary">
            <div className="mx-auto flex max-w-md flex-col gap-4 px-4 py-5 pb-[max(1.25rem,env(safe-area-inset-bottom))]">
                <header className="flex items-center gap-3">
                    {oficina?.logoUrl ? (
                        <img src={oficina.logoUrl} alt="" className="h-9 w-auto" />
                    ) : (
                        <span className="text-lg font-semibold text-brand-secondary">{oficina?.nome ?? "Maré Auto"}</span>
                    )}
                    {oficina?.logoUrl && <span className="truncate text-md font-semibold text-primary">{oficina.nome}</span>}
                </header>
                {children}
            </div>
        </div>
    );
}
