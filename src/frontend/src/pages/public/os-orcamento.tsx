// /p/os/:token/orcamento · Aprovação do orçamento pelo CLIENTE (TELAS §3.32; API §8.1). Página
// PÚBLICA: sem sessão, aberta pelo link do WhatsApp, muitas vezes no WebView do aplicativo.
// Mobile-first, alvos de 44 px, nada que dependa de hover, sem pedir permissão de nada.
//
// A tela é desenhada em torno de UMA decisão: o que fazer agora e o que pode esperar. Daí os dois
// blocos de TELAS §3.32 — "Recomendado agora" (segurança + recomendado) e "Pode esperar" — com o
// total ao vivo na barra sticky.
//
// Três regras do domínio aparecem aqui:
//   · desmarcar item de SEGURANÇA abre a confirmação explícita de RN-17 (e ela vai no hash do aceite);
//   · recusar tudo exige motivo (chips de `RejectReasonChips`);
//   · link vencido não aceita decisão, mas oferece "Pedir orçamento atualizado" (quote.update_requested).
import { type ReactNode, useEffect, useMemo, useState } from "react";
import { useParams } from "react-router";
import { useMutation, useQuery } from "@tanstack/react-query";
import { AlertTriangle, CheckCircle, Copy01, MessageChatCircle, ShieldTick } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Checkbox } from "@/components/base/checkbox/checkbox";
import { Input } from "@/components/base/input/input";
import { RejectReasonChips } from "@/components/features/orcamento/reject-reason-chips";
import { PhotoLightbox, type LightboxPhoto } from "@/components/shared/photo-lightbox";
import { PlateBadge } from "@/components/shared/plate-badge";
import { SkeletonCard } from "@/components/shared/skeleton-card";
import { TotalsBar } from "@/components/shared/totals-bar";
import { ApiError, errorMessage } from "@/lib/api";
import { type ItemPublico, orcamentoApi, orcamentoKeys } from "@/lib/api/orcamento";
import type { QuoteRejectionReason } from "@/lib/api/types";
import { GRUPO_PUBLICO_LABELS, URGENCY_COLORS, URGENCY_HINTS, validadeLabel } from "@/lib/labels/orcamento";
import { notify } from "@/lib/notify";
import { cx } from "@/utils/cx";
import { formatMoney } from "@/utils/money";

export default function PublicOsOrcamentoPage() {
    const { token = "" } = useParams();

    const [aprovados, setAprovados] = useState<Set<string>>(new Set());
    const [confirmados, setConfirmados] = useState<Set<string>>(new Set());
    const [nome, setNome] = useState("");
    const [aceite, setAceite] = useState(false);
    const [motivo, setMotivo] = useState<QuoteRejectionReason | null>(null);
    const [observacao, setObservacao] = useState("");
    const [tentou, setTentou] = useState(false);
    const [foto, setFoto] = useState<number | null>(null);
    const [resultado, setResultado] = useState<{ rotulo: string; total: number; previsao: string | null } | null>(null);

    const consulta = useQuery({
        queryKey: orcamentoKeys.publico(token),
        queryFn: ({ signal }) => orcamentoApi.publico.obter(token, signal),
        enabled: !!token,
        retry: false,
    });

    const dados = consulta.data;
    const itensAbertos = useMemo(() => {
        if (!dados?.quote) return [];
        return [...dados.quote.grupos.recomendadoAgora, ...dados.quote.grupos.podeEsperar].filter(
            (i) => !i.bloqueadoParaDecisao,
        );
    }, [dados]);

    // Tudo marcado por padrão (e o nome pré-preenchido): o caminho comum é aprovar o que a oficina
    // recomendou, e quem quer tirar algo tira.
    useEffect(() => {
        if (!dados?.quote) return;
        setAprovados(new Set(itensAbertos.map((i) => i.id)));
        setNome((atual) => atual || dados.nomeSugerido || "");
    }, [dados, itensAbertos]);

    const decidir = useMutation({
        mutationFn: () =>
            orcamentoApi.publico.decidir(token, {
                decisoes: itensAbertos.map((i) => ({
                    itemId: i.id,
                    status: aprovados.has(i.id) ? "Approved" : "Rejected",
                    confirmacaoSeguranca: confirmados.has(i.id),
                })),
                confirmacaoSegurancaItens: [...confirmados],
                nome: nome.trim(),
                aceiteTermo: aceite,
                motivoRecusaTotal: aprovados.size === 0 ? motivo : null,
                observacaoRecusa: aprovados.size === 0 && observacao.trim() ? observacao.trim() : null,
            }),
        onSuccess: (r) => setResultado({ rotulo: r.resultadoRotulo, total: r.totalAprovado, previsao: r.previsao }),
        onError: (e) => notify.error("Não deu para registrar sua escolha", errorMessage(e)),
    });

    const pedirAtualizacao = useMutation({
        mutationFn: () => orcamentoApi.publico.pedirAtualizacao(token),
        onSuccess: (r) => notify.success("Pedido enviado", r.mensagem),
        onError: (e) => notify.error("Não deu para pedir", errorMessage(e)),
    });

    // ── estados de carga e erro ──

    if (consulta.isLoading)
        return (
            <Casca>
                <SkeletonCard lines={6} media="top" />
            </Casca>
        );

    if (consulta.isError) {
        const erro = consulta.error instanceof ApiError ? consulta.error : null;
        const extra = erro?.data as { oficina?: string; telefone?: string } | undefined;
        return (
            <Casca>
                <Aviso
                    icone={<AlertTriangle className="size-8 text-fg-warning-primary" />}
                    titulo={erro?.status === 410 ? "Este orçamento venceu" : "Não encontramos este orçamento"}
                    texto={
                        erro?.status === 410
                            ? `Fale com ${extra?.oficina ?? "a oficina"} para receber um orçamento atualizado.`
                            : "Confira o link que você recebeu ou fale com a oficina."
                    }
                    telefone={extra?.telefone}
                />
            </Casca>
        );
    }

    if (!dados) return null;

    const { oficina, veiculo, quote, fotos, sinal } = dados;

    // ── decidido agora: confirmação ──
    if (resultado) {
        return (
            <Casca oficina={oficina}>
                <div className="flex flex-col items-center gap-3 rounded-2xl bg-primary p-6 text-center ring-1 ring-secondary ring-inset">
                    <CheckCircle className="size-10 text-fg-success-primary" />
                    <h1 className="text-xl font-semibold text-primary">{resultado.rotulo}</h1>
                    {resultado.total > 0 && (
                        <p className="text-md text-tertiary">
                            Total autorizado: <strong className="text-primary">{formatMoney(resultado.total)}</strong>
                        </p>
                    )}
                    {resultado.previsao && <p className="text-md text-tertiary">Previsão: {resultado.previsao}</p>}
                    <Button size="xl" className="min-h-14 w-full" href={`/p/os/${token}`}>
                        Acompanhar o serviço
                    </Button>
                    {oficina.telefone && (
                        <Button size="lg" color="secondary" className="min-h-12 w-full" href={`https://wa.me/${oficina.telefone}`}>
                            Falar com a oficina
                        </Button>
                    )}
                </div>
            </Casca>
        );
    }

    // ── estados do link ──
    if (dados.estado === "cancelado")
        return (
            <Casca oficina={oficina}>
                <Aviso
                    icone={<AlertTriangle className="size-8 text-fg-error-primary" />}
                    titulo="Este serviço foi cancelado"
                    texto="Se foi engano, fale com a oficina."
                    telefone={oficina.telefone ?? undefined}
                />
            </Casca>
        );

    if (dados.estado === "expirado")
        return (
            <Casca oficina={oficina}>
                <Aviso
                    icone={<AlertTriangle className="size-8 text-fg-warning-primary" />}
                    titulo="Este orçamento venceu"
                    texto="Os preços de peça mudam. Peça um orçamento atualizado — a oficina recebe o aviso na hora."
                    telefone={oficina.telefone ?? undefined}
                >
                    <Button
                        size="xl"
                        className="min-h-14 w-full"
                        isLoading={pedirAtualizacao.isPending}
                        showTextWhileLoading
                        isDisabled={pedirAtualizacao.isSuccess}
                        onClick={() => pedirAtualizacao.mutate()}
                    >
                        {pedirAtualizacao.isSuccess ? "Pedido enviado" : "Pedir orçamento atualizado"}
                    </Button>
                </Aviso>
            </Casca>
        );

    if (!quote || dados.estado === "respondido" || itensAbertos.length === 0) {
        const todos = quote ? [...quote.grupos.recomendadoAgora, ...quote.grupos.podeEsperar] : [];
        return (
            <Casca oficina={oficina}>
                <Cabecalho osNumero={dados.osNumero} veiculo={veiculo} />
                <div className="flex flex-col gap-2 rounded-2xl bg-primary p-4 ring-1 ring-secondary ring-inset">
                    <h1 className="text-lg font-semibold text-primary">Orçamento já respondido</h1>
                    <p className="text-sm text-tertiary">
                        {dados.respondidoEm
                            ? `Sua resposta foi registrada em ${new Date(dados.respondidoEm).toLocaleDateString("pt-BR")}.`
                            : "Sua resposta já foi registrada."}
                    </p>
                </div>
                {todos.length > 0 && <ListaEmLeitura itens={todos} />}
                <Button size="xl" className="min-h-14 w-full" href={`/p/os/${token}`}>
                    Acompanhar o serviço
                </Button>
            </Casca>
        );
    }

    // ── link aberto: a decisão ──

    const totalSelecionado = itensAbertos
        .filter((i) => aprovados.has(i.id))
        .reduce((soma, i) => soma + i.total, 0);
    const recusaTotal = aprovados.size === 0;
    const segurancaSemConfirmar = itensAbertos.some(
        (i) => i.urgencia === "Safety" && !aprovados.has(i.id) && !confirmados.has(i.id),
    );
    const podeEnviar = nome.trim().length >= 2 && aceite && !segurancaSemConfirmar && (!recusaTotal || !!motivo);

    const lightbox: LightboxPhoto[] = fotos.map((f, i) => ({ id: String(i), url: f.url, legenda: f.legenda, contexto: null }));

    function alternar(item: ItemPublico) {
        setAprovados((atual) => {
            const proximo = new Set(atual);
            if (proximo.has(item.id)) proximo.delete(item.id);
            else {
                proximo.add(item.id);
                setConfirmados((c) => {
                    const sem = new Set(c);
                    sem.delete(item.id);
                    return sem;
                });
            }
            return proximo;
        });
    }

    return (
        <Casca oficina={oficina}>
            <Cabecalho osNumero={dados.osNumero} veiculo={veiculo} />

            {quote.estimativa && (
                <div className="rounded-xl bg-warning-primary px-4 py-3 text-sm text-warning-primary">
                    Estimativa sujeita à avaliação do veículo: os valores podem mudar depois que o carro chegar.
                </div>
            )}

            {quote.round > 1 && (
                <div className="rounded-xl bg-brand-primary px-4 py-3 text-sm text-brand-secondary">
                    Encontramos um item novo durante o serviço. Abaixo está só o que precisa da sua autorização agora.
                </div>
            )}

            {validadeLabel(quote.validaAte) && (
                <p className="text-sm text-tertiary">Este orçamento {validadeLabel(quote.validaAte)}.</p>
            )}

            {fotos.length > 0 && (
                <section className="flex flex-col gap-2">
                    <h2 className="text-sm font-semibold text-primary">Fotos do diagnóstico</h2>
                    <ul className="-mx-4 flex snap-x snap-mandatory gap-2 overflow-x-auto px-4 pb-1">
                        {fotos.map((f, i) => (
                            <li key={f.url} className="w-40 shrink-0 snap-start">
                                <button type="button" onClick={() => setFoto(i)} className="w-full">
                                    <img
                                        src={f.url}
                                        alt={f.legenda ?? "Foto do veículo"}
                                        loading="lazy"
                                        className="h-28 w-full rounded-xl object-cover ring-1 ring-secondary ring-inset"
                                    />
                                </button>
                            </li>
                        ))}
                    </ul>
                </section>
            )}

            <GrupoDeItens
                titulo={GRUPO_PUBLICO_LABELS.recomendadoAgora}
                descricao="O que afeta a segurança ou pode dar problema maior se esperar."
                itens={quote.grupos.recomendadoAgora}
                aprovados={aprovados}
                confirmados={confirmados}
                textoConfirmacao={dados.textoConfirmacaoSeguranca}
                onToggle={alternar}
                onConfirmar={(itemId, valor) =>
                    setConfirmados((atual) => {
                        const proximo = new Set(atual);
                        if (valor) proximo.add(itemId);
                        else proximo.delete(itemId);
                        return proximo;
                    })
                }
            />

            <GrupoDeItens
                titulo={GRUPO_PUBLICO_LABELS.podeEsperar}
                descricao="Dá para deixar para a próxima visita."
                itens={quote.grupos.podeEsperar}
                aprovados={aprovados}
                confirmados={confirmados}
                textoConfirmacao={dados.textoConfirmacaoSeguranca}
                onToggle={alternar}
                onConfirmar={() => undefined}
            />

            {sinal && sinal.valor > 0 && (
                <section className="flex flex-col gap-3 rounded-2xl bg-primary p-4 ring-1 ring-secondary ring-inset">
                    <h2 className="text-sm font-semibold text-primary">
                        Sinal de {formatMoney(sinal.valor)} ({sinal.percentual.toLocaleString("pt-BR", { maximumFractionDigits: 2 })} %)
                    </h2>
                    <p className="text-sm text-tertiary">
                        A oficina pede este sinal para comprar as peças. Pague por PIX depois de autorizar.
                    </p>
                    {sinal.pixQrSvg && (
                        <div
                            aria-label="QR Code do PIX"
                            className="mx-auto w-40 [&>svg]:h-auto [&>svg]:w-full"
                            dangerouslySetInnerHTML={{ __html: sinal.pixQrSvg }}
                        />
                    )}
                    {sinal.pixCopiaECola && (
                        <Button
                            size="lg"
                            color="secondary"
                            className="min-h-12 w-full"
                            iconLeading={Copy01}
                            onClick={() => {
                                navigator.clipboard?.writeText(sinal.pixCopiaECola!);
                                notify.success("Código PIX copiado");
                            }}
                        >
                            Copiar código PIX
                        </Button>
                    )}
                </section>
            )}

            {recusaTotal && (
                <section className="rounded-2xl bg-primary p-4 ring-1 ring-secondary ring-inset">
                    <RejectReasonChips
                        value={motivo}
                        onChange={setMotivo}
                        observacao={observacao}
                        onObservacaoChange={setObservacao}
                        isInvalid={tentou}
                        isDisabled={decidir.isPending}
                    />
                </section>
            )}

            <section className="flex flex-col gap-4 rounded-2xl bg-primary p-4 ring-1 ring-secondary ring-inset">
                <Input
                    label="Seu nome"
                    isRequired
                    value={nome}
                    onChange={setNome}
                    placeholder="Nome completo"
                    isInvalid={tentou && nome.trim().length < 2}
                    hint={tentou && nome.trim().length < 2 ? "Escreva seu nome para confirmar." : undefined}
                />
                <Checkbox
                    size="md"
                    isSelected={aceite}
                    onChange={setAceite}
                    label={<span className="text-sm text-secondary">{dados.consentimentoTexto}</span>}
                />
                {tentou && !aceite && (
                    <p role="alert" className="text-sm text-error-primary">
                        Marque a autorização para continuar.
                    </p>
                )}
                {segurancaSemConfirmar && (
                    <p role="alert" className="flex items-start gap-2 text-sm text-error-primary">
                        <AlertTriangle className="mt-0.5 size-4 shrink-0" />
                        Confirme a recusa do item de segurança acima para continuar.
                    </p>
                )}
            </section>

            {oficina.telefone && (
                <Button
                    size="lg"
                    color="secondary"
                    className="min-h-12 w-full"
                    iconLeading={MessageChatCircle}
                    href={`https://wa.me/${oficina.telefone}`}
                >
                    Falar com a oficina
                </Button>
            )}

            <TotalsBar
                totals={{
                    maoDeObra: 0,
                    pecas: 0,
                    taxas: 0,
                    terceiros: 0,
                    descontos: quote.totais.descontos,
                    total: totalSelecionado,
                }}
                actions={
                    <>
                        <Button
                            size="xl"
                            className="min-h-14 w-full sm:w-auto"
                            iconLeading={CheckCircle}
                            isLoading={decidir.isPending}
                            showTextWhileLoading
                            isDisabled={recusaTotal}
                            onClick={() => {
                                setTentou(true);
                                if (podeEnviar && !recusaTotal) decidir.mutate();
                            }}
                        >
                            Aprovar selecionados ({formatMoney(totalSelecionado)})
                        </Button>
                        {recusaTotal && (
                            <Button
                                size="xl"
                                color="secondary-destructive"
                                className="min-h-14 w-full sm:w-auto"
                                isLoading={decidir.isPending}
                                showTextWhileLoading
                                onClick={() => {
                                    setTentou(true);
                                    if (podeEnviar) decidir.mutate();
                                }}
                            >
                                Recusar tudo
                            </Button>
                        )}
                    </>
                }
            />

            <PhotoLightbox photos={lightbox} index={foto} onIndexChange={setFoto} />
        </Casca>
    );
}

// ─────────────────────────────── blocos ───────────────────────────────

function GrupoDeItens({
    titulo,
    descricao,
    itens,
    aprovados,
    confirmados,
    textoConfirmacao,
    onToggle,
    onConfirmar,
}: {
    titulo: string;
    descricao: string;
    itens: ItemPublico[];
    aprovados: Set<string>;
    confirmados: Set<string>;
    textoConfirmacao: string;
    onToggle: (item: ItemPublico) => void;
    onConfirmar: (itemId: string, valor: boolean) => void;
}) {
    if (itens.length === 0) return null;

    return (
        <section className="flex flex-col gap-2">
            <header className="flex flex-col gap-0.5">
                <h2 className="text-md font-semibold text-primary">{titulo}</h2>
                <p className="text-sm text-tertiary">{descricao}</p>
            </header>

            <ul className="flex flex-col gap-2">
                {itens.map((item) => {
                    const marcado = aprovados.has(item.id);
                    const travado = item.bloqueadoParaDecisao;
                    const precisaConfirmar = item.urgencia === "Safety" && !travado && !marcado;

                    return (
                        <li
                            key={item.id}
                            className={cx(
                                "rounded-2xl p-4 ring-1 ring-inset",
                                travado ? "bg-secondary ring-secondary" : marcado ? "bg-brand-primary ring-brand" : "bg-primary ring-secondary",
                            )}
                        >
                            {travado ? (
                                <div className="flex flex-col gap-1">
                                    <div className="flex flex-wrap items-center gap-2">
                                        <span className="text-md font-medium text-primary">{item.descricao}</span>
                                        <Badge size="sm" color="gray">
                                            {item.aprovacaoRotulo}
                                        </Badge>
                                    </div>
                                    <span className="text-md font-semibold text-primary tabular-nums">{formatMoney(item.total)}</span>
                                </div>
                            ) : (
                                <Checkbox
                                    size="md"
                                    isSelected={marcado}
                                    onChange={() => onToggle(item)}
                                    label={
                                        <span className="flex flex-col gap-1">
                                            <span className="flex flex-wrap items-center gap-2">
                                                <span className="text-md font-medium text-primary">{item.descricao}</span>
                                                {item.urgencia === "Safety" && (
                                                    <Badge size="sm" color={URGENCY_COLORS[item.urgencia]}>
                                                        <ShieldTick className="mr-1 inline size-3" />
                                                        {item.urgenciaRotulo}
                                                    </Badge>
                                                )}
                                            </span>
                                            <span className="text-md font-semibold text-primary tabular-nums">
                                                {formatMoney(item.total)}
                                                {item.quantidade !== 1 && (
                                                    <span className="ml-1 text-xs font-normal text-tertiary">
                                                        ({item.quantidade.toLocaleString("pt-BR", { maximumFractionDigits: 3 })} ×{" "}
                                                        {formatMoney(item.precoUnitario)})
                                                    </span>
                                                )}
                                            </span>
                                        </span>
                                    }
                                    hint={item.explicacao ?? URGENCY_HINTS[item.urgencia]}
                                />
                            )}

                            {item.fotos.length > 0 && (
                                <ul className="mt-3 flex gap-2 overflow-x-auto">
                                    {item.fotos.map((url) => (
                                        <li key={url} className="shrink-0">
                                            <img
                                                src={url}
                                                alt={`Foto de ${item.descricao}`}
                                                loading="lazy"
                                                className="size-20 rounded-lg object-cover ring-1 ring-secondary ring-inset"
                                            />
                                        </li>
                                    ))}
                                </ul>
                            )}

                            {precisaConfirmar && (
                                <div className="mt-3 rounded-xl bg-error-primary p-3">
                                    <Checkbox
                                        size="md"
                                        isSelected={confirmados.has(item.id)}
                                        onChange={(valor) => onConfirmar(item.id, valor)}
                                        label={
                                            <span className="flex items-start gap-2 text-sm text-error-primary">
                                                <AlertTriangle className="mt-0.5 size-4 shrink-0" />
                                                {textoConfirmacao}
                                            </span>
                                        }
                                    />
                                </div>
                            )}
                        </li>
                    );
                })}
            </ul>
        </section>
    );
}

function ListaEmLeitura({ itens }: { itens: ItemPublico[] }) {
    return (
        <ul className="flex flex-col gap-2">
            {itens.map((item) => (
                <li key={item.id} className="flex items-center justify-between gap-3 rounded-xl bg-primary p-3 ring-1 ring-secondary ring-inset">
                    <div className="flex min-w-0 flex-col">
                        <span className="truncate text-sm font-medium text-primary">{item.descricao}</span>
                        <span className="text-xs text-tertiary">{item.aprovacaoRotulo}</span>
                    </div>
                    <span className="text-sm font-semibold text-primary tabular-nums">{formatMoney(item.total)}</span>
                </li>
            ))}
        </ul>
    );
}

function Cabecalho({
    osNumero,
    veiculo,
}: {
    osNumero: number;
    veiculo: { marca: string; modelo: string; ano: number | null; placaFormatada: string | null; imagemUrl: string | null } | null;
}) {
    return (
        <section className="flex items-center gap-3 rounded-2xl bg-primary p-3 ring-1 ring-secondary ring-inset">
            {veiculo?.imagemUrl && (
                <img src={veiculo.imagemUrl} alt="" className="h-14 w-20 rounded-lg object-cover" loading="lazy" />
            )}
            <div className="flex min-w-0 flex-col gap-1">
                <span className="truncate text-md font-semibold text-primary">
                    {veiculo ? `${veiculo.marca} ${veiculo.modelo}` : `OS ${osNumero}`}
                    {veiculo?.ano ? ` ${veiculo.ano}` : ""}
                </span>
                <div className="flex items-center gap-2">
                    {veiculo?.placaFormatada && <PlateBadge plate={veiculo.placaFormatada} size="sm" />}
                    <span className="text-xs text-tertiary">OS {osNumero}</span>
                </div>
            </div>
        </section>
    );
}

function Aviso({
    icone,
    titulo,
    texto,
    telefone,
    children,
}: {
    icone: ReactNode;
    titulo: string;
    texto: string;
    telefone?: string;
    children?: ReactNode;
}) {
    return (
        <div className="flex flex-col items-center gap-3 rounded-2xl bg-primary p-6 text-center ring-1 ring-secondary ring-inset">
            {icone}
            <h1 className="text-xl font-semibold text-primary">{titulo}</h1>
            <p className="text-md text-tertiary">{texto}</p>
            {children}
            {telefone && (
                <Button size="lg" color="secondary" className="min-h-12 w-full" href={`https://wa.me/${telefone}`}>
                    Falar com a oficina
                </Button>
            )}
        </div>
    );
}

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
