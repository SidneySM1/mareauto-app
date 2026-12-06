// /os/nova · Nova entrada (TELAS §3.5, OS-03) — a tela mais importante do sistema. Meta: 60 segundos.
//
// Decisões que sustentam a meta:
// · 5 passos em `FullscreenWizard`, um por tela no celular, com botão fixo embaixo (≥ 56 px);
// · Enter avança quando o passo é válido; `inputMode` certo vem de cada componente (placa, telefone, km);
// · veículo já cadastrado + cliente conhecido pula o passo 2 ("É este");
// · fotos sobem em segundo plano (`POST /api/arquivos`) — a OS não espera upload;
// · rascunho em localStorage por 2 h, para quem foi atender o telefone no meio;
// · 409 `os_aberta_para_veiculo` não é erro: oferece abrir a OS existente ou "criar mesmo assim".
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useNavigate, useSearchParams } from "react-router";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowRight, Camera01, CheckCircle, Copy01, FileCheck02, Plus, Share07 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { StatusBadge } from "@/components/shared/status-badge";
import { FullscreenWizard, type WizardStep } from "@/components/shared/fullscreen-wizard";
import { OfflineBanner, useOnline } from "@/components/shared/offline-banner";
import { PassoCliente } from "@/components/features/os/entrada/passo-cliente";
import { PassoConfirmar } from "@/components/features/os/entrada/passo-confirmar";
import { PassoFotos } from "@/components/features/os/entrada/passo-fotos";
import { PassoQueixa } from "@/components/features/os/entrada/passo-queixa";
import { PassoVeiculo } from "@/components/features/os/entrada/passo-veiculo";
import {
    ESTADO_INICIAL,
    type EntradaEstado,
    type FotoDaEntrada,
    descreverRascunho,
    faltando,
    lerRascunho,
    limparRascunho,
    montarPayload,
    passoValido,
    salvarRascunho,
} from "@/components/features/os/entrada/estado";
import { ApiError, errorMessage } from "@/lib/api";
import { authApi } from "@/lib/api/auth";
import { type EntradaResponse, type OsAbertaParaVeiculo, osApi, osKeys } from "@/lib/api/os";
import { veiculosApi } from "@/lib/api/veiculos";
import type { PhotoSlot } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { notify } from "@/lib/notify";

const PASSOS: WizardStep[] = [
    { key: "veiculo", label: "Placa e veículo" },
    { key: "cliente", label: "Cliente" },
    { key: "queixa", label: "Queixa e km" },
    { key: "fotos", label: "Fotos", optional: true },
    { key: "confirmar", label: "Confirmar" },
];

export default function OsNovaEntradaPage() {
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const { tenant } = useAuth();
    const online = useOnline();
    const [params] = useSearchParams();

    const [estado, setEstado] = useState<EntradaEstado>(ESTADO_INICIAL);
    const [passo, setPasso] = useState(0);
    const [fotos, setFotos] = useState<FotoDaEntrada[]>([]);
    const [criada, setCriada] = useState<EntradaResponse | null>(null);
    const [conflito, setConflito] = useState<OsAbertaParaVeiculo | null>(null);
    const [erro, setErro] = useState<string | null>(null);
    const [rascunho, setRascunho] = useState(() => lerRascunho());

    const aplicar = useCallback((patch: Partial<EntradaEstado>) => setEstado((e) => ({ ...e, ...patch })), []);

    // ── Pré-preenchimento pela URL (TELAS §3.5) ────────────────────────────
    const osOrigemId = params.get("os");
    const osOrigem = useQuery({
        queryKey: osKeys.detalhe(tenant?.id, osOrigemId ?? ""),
        queryFn: () => osApi.obter(osOrigemId!),
        enabled: !!osOrigemId,
    });

    const veiculoParam = params.get("veiculo");
    const veiculoPre = useQuery({
        queryKey: ["veiculos", tenant?.id ?? null, "ficha", veiculoParam ?? ""],
        queryFn: () => veiculosApi.ficha(veiculoParam!),
        enabled: !!veiculoParam,
    });

    useEffect(() => {
        const placa = params.get("placa");
        const garantia = params.get("garantia");
        const itens = params.get("itens");
        const agendamento = params.get("agendamento");
        aplicar({
            ...(placa ? { placa: placa.replace(/[^A-Za-z0-9]/g, "").toUpperCase() } : {}),
            ...(params.get("cliente") ? { clienteId: params.get("cliente") } : {}),
            ...(agendamento ? { agendamentoId: agendamento } : {}),
            ...(garantia ? { garantiaOsId: garantia, garantiaItemIds: itens ? itens.split(",").filter(Boolean) : [] } : {}),
        });
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, []);

    // OS de origem (Contato → T05 / Agendado → "Chegou"): veículo, cliente e queixa já vêm prontos.
    useEffect(() => {
        const detalhe = osOrigem.data;
        if (!detalhe) return;
        const { os } = detalhe;
        aplicar({
            veiculoId: os.veiculo.id,
            veiculoResumo: os.veiculo,
            placa: os.veiculo.placa ?? "",
            semPlaca: os.veiculo.formatoPlaca === "None",
            clienteId: os.cliente.id,
            clienteNome: os.cliente.nome,
            clienteTelefone: os.cliente.telefone ?? os.cliente.telefoneMascarado ?? "",
            clienteTemWhatsApp: os.cliente.temWhatsApp,
            queixa: os.queixa ?? "",
            km: os.veiculo.kmAtual ?? null,
            clienteAguardando: os.clienteAguardando,
            prazo: os.prazo,
            mecanicoId: os.mecanico?.id ?? null,
            // `Contact` vira a mesma OS por T05; `Scheduled` é retomada pelo agendamento vinculado (T07).
            osContatoId: os.status === "Contact" ? os.id : null,
            agendamentoId: os.status === "Scheduled" ? (os.agendamentoId ?? null) : null,
        });
        setPasso(2);
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [osOrigem.data]);

    useEffect(() => {
        const ficha = veiculoPre.data;
        if (!ficha) return;
        aplicar({
            veiculoId: ficha.veiculo.id,
            veiculoResumo: ficha.veiculo,
            placa: ficha.veiculo.placa ?? "",
            km: ficha.veiculo.kmAtual ?? null,
            ...(ficha.cliente ? { clienteId: ficha.cliente.id, clienteNome: ficha.cliente.nome } : {}),
        });
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [veiculoPre.data]);

    // ── Rascunho (2 h) ─────────────────────────────────────────────────────
    useEffect(() => {
        if (criada) return;
        const id = window.setTimeout(() => salvarRascunho(estado, passo), 400);
        return () => window.clearTimeout(id);
    }, [estado, passo, criada]);

    // Libera as URLs de pré-visualização ao sair (senão o blob fica preso na memória).
    const fotosRef = useRef(fotos);
    fotosRef.current = fotos;
    useEffect(
        () => () => {
            for (const f of fotosRef.current) URL.revokeObjectURL(f.previewUrl);
        },
        [],
    );

    // ── Upload das fotos em segundo plano ──────────────────────────────────
    const subir = useCallback(async (foto: FotoDaEntrada) => {
        try {
            const arquivo = await authApi.upload(foto.file, foto.file.name);
            setFotos((lista) => lista.map((f) => (f.key === foto.key ? { ...f, arquivoId: arquivo.id, status: "enviada" } : f)));
        } catch {
            setFotos((lista) => lista.map((f) => (f.key === foto.key ? { ...f, status: "falhou" } : f)));
        }
    }, []);

    const adicionarFotos = useCallback(
        (files: File[], slot: PhotoSlot | null) => {
            const novas: FotoDaEntrada[] = files.map((file, i) => ({
                key: `${Date.now()}-${i}-${Math.random().toString(36).slice(2, 8)}`,
                slot: i === 0 ? slot : null,
                previewUrl: URL.createObjectURL(file),
                arquivoId: null,
                status: "enviando",
                file,
            }));
            setFotos((lista) => [...lista, ...novas]);
            for (const foto of novas) void subir(foto);
        },
        [subir],
    );

    const removerFoto = useCallback((key: string) => {
        setFotos((lista) => {
            const alvo = lista.find((f) => f.key === key);
            if (alvo) URL.revokeObjectURL(alvo.previewUrl);
            return lista.filter((f) => f.key !== key);
        });
    }, []);

    const tentarDeNovo = useCallback(
        (key: string) => {
            const alvo = fotosRef.current.find((f) => f.key === key);
            if (!alvo) return;
            setFotos((lista) => lista.map((f) => (f.key === key ? { ...f, status: "enviando" } : f)));
            void subir({ ...alvo, status: "enviando" });
        },
        [subir],
    );

    // ── Criação ────────────────────────────────────────────────────────────
    const criar = useMutation({
        mutationFn: (criarMesmoAssim: boolean) => osApi.entrada(montarPayload(estado, fotos, criarMesmoAssim)),
        onSuccess: (resposta) => {
            limparRascunho();
            queryClient.invalidateQueries({ queryKey: osKeys.todas(tenant?.id) });
            queryClient.invalidateQueries({ queryKey: ["veiculos"] });
            setCriada(resposta);
            notify.success(`OS #${resposta.os.numero} criada`, "Recebido. Complete o check-in quando puder.");
        },
        onError: (e) => {
            setConflito(null);
            if (e instanceof ApiError && e.code === "os_aberta_para_veiculo") {
                const dados = e.data as unknown as OsAbertaParaVeiculo;
                setConflito(dados);
                setErro(e.message);
                return;
            }
            setErro(errorMessage(e, "Não deu para criar a OS agora. Tente de novo."));
        },
    });

    const valido = passoValido(passo, estado);
    const ultimo = passo === PASSOS.length - 1;
    const pendencias = useMemo(() => faltando(estado), [estado]);

    function avancar() {
        if (ultimo) {
            setErro(null);
            criar.mutate(false);
            return;
        }
        if (valido) setPasso((p) => Math.min(PASSOS.length - 1, p + 1));
    }

    function fechar() {
        const temDados = !!estado.placa || !!estado.clienteNome || !!estado.queixa;
        if (temDados && !window.confirm("Sair da nova entrada? O rascunho fica salvo por 2 horas.")) return;
        navigate("/os");
    }

    // Enter avança quando o passo está válido e o foco não está num textarea.
    useEffect(() => {
        function tecla(e: KeyboardEvent) {
            if (e.key !== "Enter" || e.shiftKey) return;
            const alvo = e.target as HTMLElement | null;
            if (alvo?.tagName === "TEXTAREA" || alvo?.getAttribute("role") === "button") return;
            if (!valido || criar.isPending) return;
            e.preventDefault();
            avancar();
        }
        window.addEventListener("keydown", tecla);
        return () => window.removeEventListener("keydown", tecla);
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [valido, passo, ultimo, criar.isPending, estado, fotos]);

    if (criada) return <Sucesso resposta={criada} />;

    return (
        <FullscreenWizard
            steps={PASSOS}
            current={passo}
            title="Nova entrada"
            onNext={avancar}
            onBack={() => setPasso((p) => Math.max(0, p - 1))}
            onClose={fechar}
            onSkip={passo === 3 ? () => setPasso(4) : undefined}
            canNext={valido && !criar.isPending}
            nextLabel="Continuar"
            finishLabel="Criar OS"
            isLoading={criar.isPending}
            footer={
                <div className="flex flex-col gap-1">
                    {!online && <OfflineBanner />}
                    {ultimo && pendencias.length > 0 && <p className="text-xs text-warning-primary">Falta: {pendencias.join(", ")}.</p>}
                    {erro && (
                        <div role="alert" className="flex flex-col gap-2 rounded-lg bg-error-primary px-3 py-2 text-sm text-error-primary">
                            <p>{erro}</p>
                            {conflito && (
                                <div className="flex flex-col gap-2 sm:flex-row">
                                    <Button size="sm" color="secondary" className="min-h-11" href={`/os/${conflito.osId}`}>
                                        Abrir OS #{conflito.osNumero}
                                    </Button>
                                    <Button
                                        size="sm"
                                        color="secondary-destructive"
                                        className="min-h-11"
                                        isLoading={criar.isPending}
                                        onClick={() => {
                                            setErro(null);
                                            criar.mutate(true);
                                        }}
                                    >
                                        Criar mesmo assim
                                    </Button>
                                </div>
                            )}
                        </div>
                    )}
                </div>
            }
        >
            {/* Banner do rascunho: só aparece antes de o usuário mexer em algo. */}
            {rascunho && passo === 0 && !estado.placa && !estado.veiculoId && (
                <div className="mb-4 flex flex-col gap-2 rounded-xl bg-brand-primary p-3 sm:flex-row sm:items-center sm:justify-between">
                    <p className="text-sm text-primary">Continuar a entrada da {descreverRascunho(rascunho.estado)}?</p>
                    <div className="flex gap-2">
                        <Button
                            size="sm"
                            className="min-h-11"
                            onClick={() => {
                                setEstado(rascunho.estado);
                                setPasso(Math.min(PASSOS.length - 1, rascunho.passo));
                                setRascunho(null);
                            }}
                        >
                            Continuar
                        </Button>
                        <Button
                            size="sm"
                            color="link-gray"
                            className="min-h-11"
                            onClick={() => {
                                limparRascunho();
                                setRascunho(null);
                            }}
                        >
                            Começar de novo
                        </Button>
                    </div>
                </div>
            )}

            {passo === 0 && (
                <PassoVeiculo
                    estado={estado}
                    aplicar={aplicar}
                    onVeiculoExistente={(dados) => {
                        aplicar({
                            veiculoId: dados.veiculo.id,
                            veiculoResumo: dados.veiculo,
                            km: dados.veiculo.kmAtual ?? null,
                            ...(dados.cliente
                                ? {
                                      clienteId: dados.cliente.id,
                                      clienteNome: dados.cliente.nome,
                                      clienteTelefone: dados.cliente.telefone ?? "",
                                  }
                                : {}),
                        });
                        // Com cliente conhecido o passo 2 não tem o que perguntar.
                        setPasso(dados.cliente ? 2 : 1);
                    }}
                />
            )}
            {passo === 1 && <PassoCliente estado={estado} aplicar={aplicar} onEscolhido={() => setPasso(2)} />}
            {passo === 2 && <PassoQueixa estado={estado} aplicar={aplicar} ultimoKm={estado.veiculoResumo?.kmAtual ?? null} />}
            {passo === 3 && (
                <PassoFotos fotos={fotos} onAdicionar={adicionarFotos} onRemover={removerFoto} onTentarDeNovo={tentarDeNovo} />
            )}
            {passo === 4 && <PassoConfirmar estado={estado} aplicar={aplicar} fotos={fotos} />}
        </FullscreenWizard>
    );
}

/** Tela de sucesso: número grande e os quatro caminhos possíveis depois da entrada (TELAS §3.5). */
function Sucesso({ resposta }: { resposta: EntradaResponse }) {
    const [copiado, setCopiado] = useState(false);

    async function compartilhar() {
        if (!resposta.linkPublico) return;
        try {
            if (navigator.share) {
                await navigator.share({ title: `OS #${resposta.os.numero}`, url: resposta.linkPublico });
                return;
            }
            await navigator.clipboard.writeText(resposta.linkPublico);
            setCopiado(true);
            notify.success("Link copiado", "Cole no WhatsApp do cliente.");
        } catch {
            notify.warning("Não deu para compartilhar", "Copie o link na tela da OS.");
        }
    }

    return (
        <div className="flex min-h-dvh flex-col items-center justify-center gap-6 px-4 py-10">
            <div className="flex flex-col items-center gap-3 text-center">
                <CheckCircle className="size-10 text-fg-success-primary" />
                <p className="text-sm text-tertiary">Ordem de serviço criada</p>
                <p className="text-display-lg font-semibold text-primary tabular-nums">#{resposta.os.numero}</p>
                <StatusBadge status={resposta.os.status} size="lg" />
                <p className="text-md text-tertiary">
                    {resposta.os.veiculo.placaFormatada ?? resposta.os.veiculo.familia} · {resposta.os.cliente.nome}
                </p>

                {resposta.mensagem && (
                    <p className="text-sm text-tertiary">
                        WhatsApp de recebimento:{" "}
                        {resposta.mensagem.status === "Pending"
                            ? `na fila${resposta.mensagem.agendadaPara ? ` · sai às ${new Date(resposta.mensagem.agendadaPara).toLocaleTimeString("pt-BR", { hour: "2-digit", minute: "2-digit" })}` : ""}`
                            : resposta.mensagem.status}
                    </p>
                )}
                {resposta.anexosPendentes.length > 0 && (
                    <p className="text-sm text-tertiary">
                        {resposta.anexosPendentes.length} {resposta.anexosPendentes.length === 1 ? "foto ainda subindo" : "fotos ainda subindo"}.
                    </p>
                )}
                {resposta.avisos.map((aviso) => (
                    <p key={aviso} className="rounded-lg bg-warning-primary px-3 py-2 text-sm text-warning-primary">
                        {aviso}
                    </p>
                ))}
            </div>

            <div className="flex w-full max-w-sm flex-col gap-2">
                <Button size="xl" className="min-h-14" iconLeading={FileCheck02} href={`/os/${resposta.os.id}/checkin`}>
                    Completar check-in agora
                </Button>
                <Button size="lg" color="secondary" className="min-h-12" iconLeading={ArrowRight} href={`/os/${resposta.os.id}/orcamento`}>
                    Orçar agora
                </Button>
                {resposta.linkPublico && (
                    <Button
                        size="lg"
                        color="secondary"
                        className="min-h-12"
                        iconLeading={copiado ? Copy01 : Share07}
                        onClick={() => void compartilhar()}
                    >
                        {copiado ? "Link copiado" : "Compartilhar link"}
                    </Button>
                )}
                <Button size="lg" color="tertiary" className="min-h-12" iconLeading={Plus} href="/os/nova">
                    Nova entrada
                </Button>
                <Button size="lg" color="link-gray" className="min-h-11" iconLeading={Camera01} href={`/os/${resposta.os.id}`}>
                    Abrir a OS #{resposta.os.numero}
                </Button>
            </div>
        </div>
    );
}
