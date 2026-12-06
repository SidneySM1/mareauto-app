// /os/:id/entrega · Entrega do veículo (TELAS §3.9, OS-11) — aplica T26.
//
// Passos: Conferência (10, desta tela) + os REGISTRADOS por outros módulos via `useDeliverySteps()`
// (o financeiro registra "Pagamento", ordem 20) + Termo e assinatura (30, desta tela). Sem o passo
// Pagamento, a conferência mostra o toggle informativo "Pagamento recebido" (PLANO §6.34).
//
// Assinatura por link: `POST /entrega` com `aceite.metodo="PublicLink"` e sem `aceiteId` grava o
// rascunho no servidor e devolve 202; a tela entra em "Aguardando assinatura" com polling de 5 s e,
// quando o aceite chega, repete o POST com `aceiteId` para concluir.
import { useEffect, useMemo, useState } from "react";
import { useNavigate, useParams } from "react-router";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { AlertTriangle, Check, CheckCircle, Printer, RefreshCw02, Send01, ShieldTick } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Checkbox } from "@/components/base/checkbox/checkbox";
import { Input } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { Toggle } from "@/components/base/toggle/toggle";
import { ChipGroup } from "@/components/shared/chip-group";
import { ErrorState } from "@/components/shared/error-state";
import { FullscreenWizard, type WizardStep } from "@/components/shared/fullscreen-wizard";
import { KmInput } from "@/components/shared/km-input";
import { SignaturePad } from "@/components/shared/signature-pad";
import { SkeletonCard } from "@/components/shared/skeleton-card";
import { ApiError, errorMessage } from "@/lib/api";
import { type EntregaRequest, type EntregaResponse, osApi, osKeys } from "@/lib/api/os";
import type { AcceptanceMethod, FiscalDocumentType } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { useDeliverySteps } from "@/lib/os-extensions";
import { FISCAL_DOCUMENT_TYPE_LABELS, dataHora, hora, kmLabel, moneyLabel } from "@/lib/labels/os";
import { notify } from "@/lib/notify";
import { useSettings } from "@/lib/settings";

const METODOS: { id: AcceptanceMethod; label: string; hint: string }[] = [
    { id: "ScreenSignature", label: "Assinar aqui", hint: "O cliente assina nesta tela." },
    { id: "PublicLink", label: "Assinar no celular", hint: "Manda o link por WhatsApp e espera o aceite." },
    { id: "ThirdParty", label: "Retirado por terceiro", hint: "Nome, documento e vínculo de quem levou." },
    { id: "Refused", label: "Recusou assinar", hint: "Fica registrado com o usuário logado como testemunha." },
];

const TIPOS_FISCAIS: FiscalDocumentType[] = ["None", "NFSe", "NFe", "Cupom"];

export default function OsEntregaPage() {
    const { id = "" } = useParams();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const { tenant } = useAuth();
    const { isModuleEnabled, termos } = useSettings();
    const passosRegistrados = useDeliverySteps();

    const [passo, setPasso] = useState(0);
    const [executados, setExecutados] = useState<Record<string, { executado: boolean; justificativa: string }>>({});
    const [pertencesConferidos, setPertencesConferidos] = useState(false);
    const [kmSaida, setKmSaida] = useState<number | null>(null);
    const [pagamentoRecebido, setPagamentoRecebido] = useState(false);
    const [metodo, setMetodo] = useState<AcceptanceMethod>("ScreenSignature");
    const [nomeAssinante, setNomeAssinante] = useState("");
    const [assinatura, setAssinatura] = useState<string | null>(null);
    const [documento, setDocumento] = useState("");
    const [vinculo, setVinculo] = useState("");
    const [aceitouTermo, setAceitouTermo] = useState(false);
    const [fiscalTipo, setFiscalTipo] = useState<FiscalDocumentType>("None");
    const [fiscalNumero, setFiscalNumero] = useState("");
    const [fiscalUrl, setFiscalUrl] = useState("");
    const [erro, setErro] = useState<string | null>(null);
    const [motivos, setMotivos] = useState<string[]>([]);
    const [concluida, setConcluida] = useState<EntregaResponse | null>(null);

    const financeiro = isModuleEnabled("financeiro");

    const pre = useQuery({
        queryKey: osKeys.entrega(tenant?.id, id),
        queryFn: () => osApi.entrega(id),
        enabled: !!id && !concluida,
        // Enquanto espera a assinatura pelo link, confere a cada 5 s (TELAS §3.9).
        refetchInterval: (consulta) => (consulta.state.data?.aguardandoAssinatura && !consulta.state.data.aguardandoAssinatura.aceite ? 5_000 : false),
    });

    const detalhe = useQuery({
        queryKey: osKeys.detalhe(tenant?.id, id),
        queryFn: () => osApi.obter(id),
        enabled: !!id,
    });

    // Pré-conferência: o que o mecânico marcou já vem conferido.
    useEffect(() => {
        const dados = pre.data;
        if (!dados) return;
        setExecutados((atual) =>
            Object.keys(atual).length
                ? atual
                : Object.fromEntries(dados.itens.map((i) => [i.quoteItemId, { executado: i.executado, justificativa: i.justificativa ?? "" }])),
        );
        setKmSaida((atual) => atual ?? dados.kmSaida ?? dados.kmEntrada ?? null);
        setFiscalTipo((atual) => (atual === "None" ? (dados.fiscal?.tipo ?? "None") : atual));
        setFiscalNumero((atual) => atual || dados.fiscal?.numero || "");
        if (dados.aguardandoAssinatura) setMetodo("PublicLink");
    }, [pre.data]);

    useEffect(() => {
        if (detalhe.data && !nomeAssinante) setNomeAssinante(detalhe.data.os.cliente.nome);
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [detalhe.data]);

    // Conferência (10) + passos de outros módulos + Termo (30), tudo na mesma ordem do registro.
    const passos = useMemo<WizardStep[]>(
        () => [
            { key: "conferencia", label: "Conferência" },
            ...passosRegistrados.filter((p) => p.order > 10 && p.order < 30).map((p) => ({ key: p.key, label: p.label, optional: p.optional })),
            { key: "termo", label: "Termo e assinatura" },
        ],
        [passosRegistrados],
    );

    const chaveDoPasso = passos[passo]?.key ?? "conferencia";
    const aguardando = pre.data?.aguardandoAssinatura ?? null;
    const aceiteDoLink = aguardando?.aceite ?? null;

    function corpo(aceiteId?: string | null): EntregaRequest {
        return {
            kmSaida: kmSaida ?? pre.data?.kmEntrada ?? 0,
            itens: Object.entries(executados).map(([quoteItemId, v]) => ({
                quoteItemId,
                executado: v.executado,
                justificativa: v.executado ? null : v.justificativa.trim() || null,
            })),
            pertencesConferidos,
            aceite: {
                metodo,
                nomeAssinante: nomeAssinante.trim(),
                assinaturaBase64: metodo === "ScreenSignature" ? assinatura : null,
                documento: metodo === "ThirdParty" ? documento.trim() || null : null,
                vinculo: metodo === "ThirdParty" ? vinculo.trim() || null : null,
                aceiteId: aceiteId ?? null,
            },
            ...(fiscalTipo !== "None" ? { fiscal: { tipo: fiscalTipo, numero: fiscalNumero.trim() || null, url: fiscalUrl.trim() || null } } : {}),
            ...(pre.data?.rowVersion !== undefined ? { rowVersion: pre.data.rowVersion } : {}),
        };
    }

    const entregar = useMutation({
        mutationFn: (aceiteId?: string | null) => osApi.entregar(id, corpo(aceiteId)),
        onSuccess: (resposta) => {
            queryClient.invalidateQueries({ queryKey: osKeys.todas(tenant?.id) });
            if (resposta.aguardandoAssinatura) {
                notify.success("Link enviado", "Avisamos o cliente. A tela espera a assinatura.");
                pre.refetch();
                return;
            }
            setConcluida(resposta);
            notify.success(`OS #${resposta.os.numero} entregue`, "Garantias geradas e cliente avisado.");
        },
        onError: (e) => {
            setMotivos([]);
            if (e instanceof ApiError && (e.code === "transicao_invalida" || e.code === "pagamento_pendente" || e.code === "aceite_incompleto")) {
                setMotivos(((e.data as { motivos?: string[] } | undefined)?.motivos ?? []) as string[]);
                setErro(e.message);
                return;
            }
            setErro(errorMessage(e, "Não deu para concluir a entrega agora."));
        },
    });

    const cancelarAssinatura = useMutation({
        mutationFn: () => osApi.cancelarAssinatura(id),
        onSuccess: () => {
            pre.refetch();
            setMetodo("ScreenSignature");
            notify.success("Pedido de assinatura cancelado", "Escolha outro jeito de assinar.");
        },
        onError: (e) => notify.error("Não deu para cancelar", errorMessage(e)),
    });

    if (pre.isError)
        return (
            <div className="px-4 py-6 lg:px-8">
                <ErrorState error={pre.error} onRetry={() => pre.refetch()} isRetrying={pre.isFetching} />
            </div>
        );

    if (concluida) return <EntregaConcluida resposta={concluida} />;

    if (pre.isLoading || !pre.data)
        return (
            <div className="flex flex-col gap-4 px-4 py-6 lg:px-8">
                <SkeletonCard lines={5} />
            </div>
        );

    const dados = pre.data;
    const numero = detalhe.data?.os.numero ?? 0;
    const ultimo = passo === passos.length - 1;

    const semJustificativa = Object.values(executados).some((v) => !v.executado && v.justificativa.trim().length < 3);
    const termoOk = metodo === "Refused" || aceitouTermo;
    const nomeOk = nomeAssinante.trim().length >= 2;
    const terceiroOk = metodo !== "ThirdParty" || (!!documento.trim() && !!vinculo.trim());
    const assinaturaPorLinkPendente = metodo === "PublicLink" && !aceiteDoLink;

    const podeFinalizar = nomeOk && termoOk && terceiroOk && !semJustificativa;

    function avancar() {
        if (!ultimo) {
            setPasso((p) => p + 1);
            return;
        }
        setErro(null);
        // Link sem aceite ainda: o POST grava o rascunho e dispara a mensagem (202).
        entregar.mutate(aceiteDoLink?.id ?? null);
    }

    return (
        <FullscreenWizard
            steps={passos}
            current={passo}
            title={`Entrega da OS #${numero}`}
            onNext={avancar}
            onBack={() => setPasso((p) => Math.max(0, p - 1))}
            onClose={() => navigate(`/os/${id}`)}
            canNext={(!ultimo || podeFinalizar) && !entregar.isPending}
            nextLabel="Continuar"
            finishLabel={assinaturaPorLinkPendente ? "Enviar para assinar" : "Entregar veículo"}
            isLoading={entregar.isPending}
            footer={
                erro ? (
                    <div role="alert" className="flex flex-col gap-1 rounded-lg bg-error-primary px-3 py-2 text-sm text-error-primary">
                        <p className="flex items-start gap-2 font-medium">
                            <AlertTriangle className="mt-0.5 size-4 shrink-0" />
                            {erro}
                        </p>
                        {motivos.length > 0 && (
                            <ul className="ml-6 list-disc">
                                {motivos.map((m) => (
                                    <li key={m}>{m}</li>
                                ))}
                            </ul>
                        )}
                    </div>
                ) : undefined
            }
        >
            {/* ── Passo Conferência ──────────────────────────────────────── */}
            {chaveDoPasso === "conferencia" && (
                <div className="flex flex-col gap-5">
                    <section className="flex flex-col gap-3">
                        <h3 className="text-md font-semibold text-primary">O que foi feito</h3>
                        {dados.itens.length === 0 ? (
                            <p className="text-sm text-tertiary">Nenhum item aprovado nesta OS.</p>
                        ) : (
                            <ul className="flex flex-col gap-2">
                                {dados.itens.map((item) => {
                                    const estado = executados[item.quoteItemId] ?? { executado: item.executado, justificativa: "" };
                                    return (
                                        <li key={item.quoteItemId} className="flex flex-col gap-2 rounded-lg bg-secondary p-3">
                                            <Checkbox
                                                size="md"
                                                label={item.descricao}
                                                hint={`${item.quantidade}× · ${moneyLabel(item.valorTotal)}`}
                                                isSelected={estado.executado}
                                                onChange={(executado) =>
                                                    setExecutados((atual) => ({ ...atual, [item.quoteItemId]: { ...estado, executado } }))
                                                }
                                            />
                                            {!estado.executado && (
                                                <Input
                                                    label="Por que não foi feito?"
                                                    size="md"
                                                    isRequired
                                                    maxLength={300}
                                                    value={estado.justificativa}
                                                    placeholder="Ex.: peça não chegou; cliente vai voltar"
                                                    onChange={(v: string) => setExecutados((atual) => ({ ...atual, [item.quoteItemId]: { ...estado, justificativa: v } }))}
                                                />
                                            )}
                                        </li>
                                    );
                                })}
                            </ul>
                        )}
                    </section>

                    <KmInput value={kmSaida} onChange={setKmSaida} label="Km de saída" lastKm={dados.kmEntrada} size="lg" isRequired />

                    <Toggle
                        size="md"
                        label="Pertences conferidos com o cliente"
                        hint={dados.pertences ? `No carro: ${dados.pertences}` : "Documento, estepe, macaco, som…"}
                        isSelected={pertencesConferidos}
                        onChange={setPertencesConferidos}
                    />

                    {/* Sem o módulo Financeiro o pagamento é só um registro informativo (PLANO §6.34). */}
                    {!financeiro && !passosRegistrados.some((p) => p.key === "pagamento") && (
                        <section className="flex flex-col gap-2 rounded-xl bg-secondary p-3">
                            <Toggle
                                size="md"
                                label="Pagamento recebido"
                                hint="O módulo Financeiro está desligado: isto é só um registro, não controla valores."
                                isSelected={pagamentoRecebido}
                                onChange={setPagamentoRecebido}
                            />
                        </section>
                    )}

                    {financeiro && dados.saldo !== null && dados.saldo > 0 && (
                        <p className="flex items-start gap-2 rounded-lg bg-warning-primary px-3 py-2 text-sm text-warning-primary">
                            <AlertTriangle className="mt-0.5 size-4 shrink-0" />
                            Saldo em aberto de {moneyLabel(dados.saldo)}. O passo de pagamento resolve antes da entrega.
                        </p>
                    )}
                </div>
            )}

            {/* ── Passos de outros módulos (ex.: Pagamento do financeiro) ── */}
            {chaveDoPasso !== "conferencia" &&
                chaveDoPasso !== "termo" &&
                (passosRegistrados.find((p) => p.key === chaveDoPasso)?.element ?? (
                    <p className="text-sm text-tertiary">Este passo não está disponível agora.</p>
                ))}

            {/* ── Passo Termo e assinatura ───────────────────────────────── */}
            {chaveDoPasso === "termo" && (
                <div className="flex flex-col gap-5">
                    <section className="flex flex-col gap-2">
                        <h3 className="text-md font-semibold text-primary">Termo de entrega</h3>
                        <div className="max-h-56 overflow-y-auto rounded-lg bg-secondary p-3 text-sm whitespace-pre-wrap text-secondary">
                            {dados.termo || termos?.termoEntrega || "A oficina entrega o veículo com os serviços aprovados executados."}
                        </div>
                    </section>

                    {dados.garantias.length > 0 && (
                        <section className="flex flex-col gap-2 rounded-xl bg-success-primary p-3">
                            <h3 className="flex items-center gap-2 text-sm font-semibold text-primary">
                                <ShieldTick className="size-4 shrink-0 text-fg-success-primary" />
                                Garantias que vão ser geradas
                            </h3>
                            <ul className="flex flex-col gap-1 text-sm text-secondary">
                                {dados.garantias.map((g) => (
                                    <li key={g.descricao}>
                                        {g.descricao} · até {g.ate ? dataHora(g.ate) : `${g.dias ?? 0} dias`}
                                        {g.ateKm ? ` ou ${kmLabel(g.ateKm)}` : ""}
                                    </li>
                                ))}
                            </ul>
                        </section>
                    )}

                    <div className="flex flex-col gap-2">
                        <span className="text-sm font-medium text-secondary">Como o cliente vai aceitar</span>
                        <ChipGroup
                            aria-label="Método de aceite"
                            options={METODOS.map((m) => ({ id: m.id, label: m.label }))}
                            value={metodo}
                            onChange={(valor) => {
                                if (valor) setMetodo(valor as AcceptanceMethod);
                            }}
                            allowEmpty={false}
                            size="md"
                        />
                        <p className="text-xs text-tertiary">{METODOS.find((m) => m.id === metodo)?.hint}</p>
                    </div>

                    <Input
                        label={metodo === "ThirdParty" ? "Quem está retirando" : "Nome de quem aceita"}
                        size="lg"
                        isRequired
                        maxLength={120}
                        value={nomeAssinante}
                        onChange={(v: string) => setNomeAssinante(v)}
                    />

                    {metodo === "ThirdParty" && (
                        <div className="grid gap-3 sm:grid-cols-2">
                            <Input label="Documento" size="md" isRequired maxLength={20} value={documento} onChange={(v: string) => setDocumento(v)} />
                            <Input
                                label="Vínculo com o cliente"
                                size="md"
                                isRequired
                                maxLength={60}
                                placeholder="Ex.: filho, motorista"
                                value={vinculo}
                                onChange={(v: string) => setVinculo(v)}
                            />
                        </div>
                    )}

                    {metodo === "ScreenSignature" && <SignaturePad fullscreen onChange={setAssinatura} />}

                    {metodo === "PublicLink" && (
                        <AguardandoAssinatura
                            aguardando={aguardando}
                            onReenviar={() => entregar.mutate(null)}
                            onTrocarMetodo={() => cancelarAssinatura.mutate()}
                            isPending={entregar.isPending || cancelarAssinatura.isPending}
                        />
                    )}

                    {metodo === "Refused" && (
                        <p className="flex items-start gap-2 rounded-lg bg-warning-primary px-3 py-2 text-sm text-warning-primary">
                            <AlertTriangle className="mt-0.5 size-4 shrink-0" />
                            Você entra como testemunha da recusa. Informe quem retirou o veículo no campo acima.
                        </p>
                    )}

                    {metodo !== "Refused" && (
                        <Checkbox
                            size="md"
                            label="O cliente leu e aceitou o termo de entrega"
                            isSelected={aceitouTermo}
                            onChange={setAceitouTermo}
                        />
                    )}

                    <section className="flex flex-col gap-3 rounded-xl bg-secondary p-3">
                        <h3 className="text-sm font-semibold text-primary">Nota fiscal (opcional)</h3>
                        <div className="grid gap-3 sm:grid-cols-3">
                            <Select
                                label="Tipo"
                                options={TIPOS_FISCAIS.map((t) => ({ id: t, label: FISCAL_DOCUMENT_TYPE_LABELS[t] }))}
                                value={fiscalTipo}
                                onChange={(v) => setFiscalTipo(v as FiscalDocumentType)}
                            />
                            <Input label="Número" size="md" maxLength={60} value={fiscalNumero} onChange={(v: string) => setFiscalNumero(v)} />
                            <Input label="Link do documento" size="md" value={fiscalUrl} onChange={(v: string) => setFiscalUrl(v)} />
                        </div>
                    </section>

                    {semJustificativa && (
                        <p className="text-sm text-warning-primary">Todo item não executado precisa de uma justificativa de pelo menos 3 letras.</p>
                    )}
                </div>
            )}
        </FullscreenWizard>
    );
}

function AguardandoAssinatura({
    aguardando,
    onReenviar,
    onTrocarMetodo,
    isPending,
}: {
    aguardando: { solicitadoEm: string; linkPublico: string | null; aceite: { id: string; nome: string; aceitoEm: string } | null } | null;
    onReenviar: () => void;
    onTrocarMetodo: () => void;
    isPending: boolean;
}) {
    if (!aguardando) {
        return (
            <p className="flex items-start gap-2 rounded-lg bg-secondary p-3 text-sm text-tertiary">
                <Send01 className="mt-0.5 size-4 shrink-0" />
                Ao concluir, mandamos o link do termo pelo WhatsApp do cliente. A OS continua em Pronto até ele assinar.
            </p>
        );
    }

    if (aguardando.aceite) {
        return (
            <div className="flex flex-col gap-2 rounded-xl bg-success-primary p-3">
                <p className="flex items-center gap-2 text-sm font-semibold text-primary">
                    <CheckCircle className="size-4 shrink-0 text-fg-success-primary" />
                    Assinado por {aguardando.aceite.nome} às {hora(aguardando.aceite.aceitoEm)}
                </p>
                <p className="text-sm text-secondary">Agora é só concluir a entrega.</p>
            </div>
        );
    }

    return (
        <div className="flex flex-col gap-3 rounded-xl bg-secondary p-3">
            <p className="flex items-center gap-2 text-sm font-semibold text-primary">
                {/* `motion-safe` para respeitar prefers-reduced-motion. */}
                <span className="size-2 rounded-full bg-brand-solid motion-safe:animate-pulse" />
                Aguardando assinatura do cliente
            </p>
            <p className="text-sm text-tertiary">Pedido em {dataHora(aguardando.solicitadoEm)}. Esta tela confere sozinha a cada 5 segundos.</p>
            {aguardando.linkPublico && <p className="text-xs break-all text-quaternary">{aguardando.linkPublico}</p>}
            <div className="flex flex-wrap gap-2">
                <Button size="md" color="secondary" className="min-h-11" iconLeading={RefreshCw02} isLoading={isPending} onClick={onReenviar}>
                    Reenviar link
                </Button>
                <Button size="md" color="link-gray" className="min-h-11" isLoading={isPending} onClick={onTrocarMetodo}>
                    Trocar método
                </Button>
            </div>
        </div>
    );
}

function EntregaConcluida({ resposta }: { resposta: EntregaResponse }) {
    return (
        <div className="flex min-h-dvh flex-col items-center justify-center gap-6 px-4 py-10">
            <div className="flex flex-col items-center gap-3 text-center">
                <CheckCircle className="size-10 text-fg-success-primary" />
                <p className="text-display-sm font-semibold text-primary tabular-nums">OS #{resposta.os.numero} entregue</p>
                <p className="text-md text-tertiary">
                    {resposta.os.veiculo.placaFormatada ?? resposta.os.veiculo.familia} · {resposta.os.cliente.nome}
                </p>
                {resposta.garantias.length > 0 && (
                    <div className="flex flex-col items-center gap-1">
                        <Badge size="sm" color="success" type="pill-color">
                            {resposta.garantias.length} {resposta.garantias.length === 1 ? "garantia gerada" : "garantias geradas"}
                        </Badge>
                        <ul className="text-sm text-tertiary">
                            {resposta.garantias.map((g) => (
                                <li key={g.id}>
                                    {g.descricao} · até {g.ate ? new Date(g.ate).toLocaleDateString("pt-BR") : "—"}
                                    {g.ateKm ? ` ou ${kmLabel(g.ateKm)}` : ""}
                                </li>
                            ))}
                        </ul>
                    </div>
                )}
                {resposta.mensagens.length > 0 && (
                    <p className="flex items-center gap-2 text-sm text-tertiary">
                        <Check className="size-4 text-fg-success-primary" />
                        Cliente avisado pelo WhatsApp.
                    </p>
                )}
            </div>

            <div className="flex w-full max-w-sm flex-col gap-2">
                <Button size="xl" className="min-h-14" iconLeading={Printer} href={`/os/${resposta.os.id}/imprimir`}>
                    Imprimir
                </Button>
                <Button size="lg" color="secondary" className="min-h-12" href="/os/nova">
                    Nova entrada
                </Button>
                <Button size="lg" color="link-gray" className="min-h-11" href={`/os/${resposta.os.id}`}>
                    Voltar para a OS
                </Button>
            </div>
        </div>
    );
}
