// /mensagens (TELAS §3.26): abas Modelos, Regras e Fila.
// Modelos: eventos agrupados (Cliente/Equipe/Resumos/Integrações) com editor e prévia.
// Regras: tabela evento × ligado × canais × papéis × janela × dedupe, edição em slideout.
// Fila: OutboxMessage com filtros, contadores, reenviar e cancelar.
import { useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { MessageChatSquare } from "@untitledui/icons";
import { useSearchParams } from "react-router";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Select } from "@/components/base/select/select";
import { QueueTable } from "@/components/features/mensagens/queue-table";
import { RuleSlideout } from "@/components/features/mensagens/rule-slideout";
import { TemplateEditor } from "@/components/features/mensagens/template-editor";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { FilterBar } from "@/components/shared/filter-bar";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { errorMessage } from "@/lib/api";
import {
    type EventoMensagem,
    type FilaFiltros,
    type FilaItem,
    type ModeloMensagem,
    type SalvarRegraPayload,
    mensagensApi,
    mensagensKeys,
} from "@/lib/api/mensagens";
import type { OutboxStatus } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { USER_ROLE_LABELS } from "@/lib/labels";
import {
    MESSAGE_GROUP_ORDER,
    NOTIFICATION_CHANNEL_SHORT_LABELS,
    WINDOW_KIND_SHORT_LABELS,
    dedupeLabel,
} from "@/lib/labels/mensagens";
import { notify } from "@/lib/notify";
import { cx } from "@/utils/cx";

type Aba = "modelos" | "regras" | "fila";

const STATUS_FILTROS: { id: OutboxStatus | ""; label: string }[] = [
    { id: "", label: "Todas" },
    { id: "Pending", label: "Aguardando" },
    { id: "Sent", label: "Enviadas" },
    { id: "Retry", label: "Vão repetir" },
    { id: "Failed", label: "Falharam" },
    { id: "Suppressed", label: "Não enviadas" },
    { id: "Cancelled", label: "Canceladas" },
];

const CANAL_FILTROS = [
    { id: "", label: "Todos os canais" },
    { id: "WhatsAppText", label: "WhatsApp (texto)" },
    { id: "WhatsAppMedia", label: "WhatsApp (mídia)" },
    { id: "Email", label: "E-mail" },
];

export default function MensagensPage() {
    const { tenant, can } = useAuth();
    const tenantId = tenant?.id ?? null;
    const [params, setParams] = useSearchParams();

    const podeModelos = can("mensagens.templates");
    const podeRegras = can("mensagens.regras");
    const podeFila = can("mensagens.fila");

    const abaInicial = (params.get("aba") as Aba | null) ?? (podeModelos ? "modelos" : "fila");
    const [aba, setAbaEstado] = useState<Aba>(abaInicial);
    const setAba = (nova: Aba) => {
        setAbaEstado(nova);
        const p = new URLSearchParams(params);
        p.set("aba", nova);
        setParams(p, { replace: true });
    };

    const abas: { id: Aba; label: string; visivel: boolean }[] = [
        { id: "modelos", label: "Modelos", visivel: podeModelos },
        { id: "regras", label: "Regras", visivel: podeRegras },
        { id: "fila", label: "Fila", visivel: podeFila },
    ];
    const abasVisiveis = abas.filter((a) => a.visivel);

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header>
                <h1 className="text-display-xs font-semibold text-primary">Mensagens</h1>
                <p className="text-md text-tertiary">
                    O que a oficina avisa, para quem, em que canal e quando. Nada sai fora da janela nem sem consentimento.
                </p>
            </header>

            {abasVisiveis.length > 1 && (
                <FilterBar
                    aria-label="Abas de mensagens"
                    variant="tabs"
                    options={abasVisiveis.map((a) => ({ id: a.id, label: a.label }))}
                    value={aba}
                    onChange={(id) => setAba(id as Aba)}
                />
            )}

            {aba === "modelos" && podeModelos && <AbaModelos tenantId={tenantId} />}
            {aba === "regras" && podeRegras && <AbaRegras tenantId={tenantId} />}
            {aba === "fila" && podeFila && <AbaFila tenantId={tenantId} />}

            {!podeModelos && !podeRegras && !podeFila && (
                <EmptyState title="Sem acesso a Mensagens" description="Fale com o dono ou o gerente da oficina." icon={MessageChatSquare} />
            )}
        </div>
    );
}

// ───────────────────────── Modelos ─────────────────────────

function AbaModelos({ tenantId }: { tenantId: string | null }) {
    const queryClient = useQueryClient();
    const [selecionado, setSelecionado] = useState<{ eventKey: string; modeloId: string } | null>(null);

    const eventos = useQuery({
        queryKey: mensagensKeys.eventos(tenantId),
        queryFn: () => mensagensApi.eventos(),
        enabled: !!tenantId,
    });

    const variaveis = useQuery({
        queryKey: mensagensKeys.variaveis(tenantId),
        queryFn: () => mensagensApi.variaveis(),
        enabled: !!tenantId,
        staleTime: 30 * 60_000,
    });

    const invalidar = () => queryClient.invalidateQueries({ queryKey: mensagensKeys.eventos(tenantId) });

    const salvar = useMutation({
        mutationFn: ({ evento, modelo, corpo, assunto }: { evento: EventoMensagem; modelo: ModeloMensagem; corpo: string; assunto: string | null }) =>
            mensagensApi.salvarModelo(evento.eventKey, modelo.canal, modelo.audiencia, { corpo, assunto }),
        onSuccess: (r) => {
            invalidar();
            if (r.avisos.length > 0) notify.warning("Modelo salvo com avisos", r.avisos[0]);
            else notify.success("Modelo salvo");
        },
        onError: (e) => notify.warning("Não deu para salvar", errorMessage(e)),
    });

    const restaurar = useMutation({
        mutationFn: ({ evento, modelo }: { evento: EventoMensagem; modelo: ModeloMensagem }) =>
            mensagensApi.restaurarModelo(evento.eventKey, modelo.canal, modelo.audiencia),
        onSuccess: () => {
            invalidar();
            notify.success("Texto padrão restaurado");
        },
        onError: (e) => notify.warning("Não deu para restaurar", errorMessage(e)),
    });

    const teste = useMutation({
        mutationFn: ({ evento, modelo }: { evento: EventoMensagem; modelo: ModeloMensagem }) =>
            mensagensApi.enviarTeste(evento.eventKey, modelo.canal),
        onSuccess: () => notify.success("Teste na fila", "Você recebe no seu WhatsApp em instantes."),
        onError: (e) => notify.warning("Não deu para enviar o teste", errorMessage(e)),
    });

    if (eventos.isLoading) return <SkeletonList count={4} />;
    if (eventos.isError) return <ErrorState error={eventos.error} onRetry={() => eventos.refetch()} />;

    const porGrupo = MESSAGE_GROUP_ORDER.map((grupo) => ({
        grupo,
        itens: (eventos.data ?? []).filter((e) => e.grupo === grupo),
    })).filter((g) => g.itens.length > 0);

    const eventoAtivo = eventos.data?.find((e) => e.eventKey === selecionado?.eventKey) ?? null;
    const modeloAtivo = eventoAtivo?.templates.find((t) => t.id === selecionado?.modeloId) ?? null;

    return (
        <>
            <div className="flex flex-col gap-6">
                {porGrupo.map(({ grupo, itens }) => (
                    <section key={grupo} className="flex flex-col gap-2">
                        <h2 className="text-sm font-semibold text-secondary">{grupo}</h2>
                        <ul className="divide-y divide-secondary overflow-hidden rounded-xl bg-primary shadow-xs ring-1 ring-secondary ring-inset">
                            {itens.map((evento) => (
                                <li key={evento.eventKey} className="flex flex-col gap-2 px-4 py-3 sm:flex-row sm:items-center sm:justify-between">
                                    <div className="min-w-0">
                                        <p className="text-sm font-medium text-primary">{evento.rotulo}</p>
                                        <p className="text-xs text-tertiary">{evento.descricao}</p>
                                    </div>
                                    <div className="flex flex-wrap gap-1.5">
                                        {evento.templates.length === 0 && (
                                            <span className="text-xs text-tertiary">Texto escrito na hora (sem modelo)</span>
                                        )}
                                        {evento.templates.map((modelo) => (
                                            <Button
                                                key={modelo.id}
                                                size="sm"
                                                color={modelo.padrao ? "tertiary" : "secondary"}
                                                onClick={() => setSelecionado({ eventKey: evento.eventKey, modeloId: modelo.id })}
                                            >
                                                {modelo.canalRotulo} · {modelo.audienciaRotulo}
                                            </Button>
                                        ))}
                                    </div>
                                </li>
                            ))}
                        </ul>
                    </section>
                ))}
            </div>

            <BottomSheet
                open={!!modeloAtivo}
                onClose={() => setSelecionado(null)}
                title={eventoAtivo?.rotulo ?? ""}
                description={eventoAtivo?.descricao}
                size="full"
                desktopWidthClassName="sm:max-w-[720px]"
                isDismissable={!salvar.isPending}
            >
                {eventoAtivo && modeloAtivo && (
                    <TemplateEditor
                        evento={eventoAtivo}
                        modelo={modeloAtivo}
                        variaveis={variaveis.data ?? []}
                        isSalvando={salvar.isPending}
                        isRestaurando={restaurar.isPending}
                        isTestando={teste.isPending}
                        onSalvar={async (corpo, assunto) => {
                            await salvar.mutateAsync({ evento: eventoAtivo, modelo: modeloAtivo, corpo, assunto });
                        }}
                        onRestaurar={async () => {
                            await restaurar.mutateAsync({ evento: eventoAtivo, modelo: modeloAtivo });
                        }}
                        onEnviarTeste={
                            modeloAtivo.canal === "WhatsApp"
                                ? async () => {
                                      await teste.mutateAsync({ evento: eventoAtivo, modelo: modeloAtivo });
                                  }
                                : undefined
                        }
                    />
                )}
            </BottomSheet>
        </>
    );
}

// ───────────────────────── Regras ─────────────────────────

function AbaRegras({ tenantId }: { tenantId: string | null }) {
    const queryClient = useQueryClient();
    const { can } = useAuth();
    const [emEdicao, setEmEdicao] = useState<EventoMensagem | null>(null);

    const eventos = useQuery({
        queryKey: mensagensKeys.eventos(tenantId),
        queryFn: () => mensagensApi.eventos(),
        enabled: !!tenantId,
    });

    const salvar = useMutation({
        mutationFn: ({ eventKey, payload }: { eventKey: string; payload: SalvarRegraPayload }) => mensagensApi.salvarRegra(eventKey, payload),
        onSuccess: () => {
            queryClient.invalidateQueries({ queryKey: mensagensKeys.eventos(tenantId) });
            notify.success("Regra salva");
            setEmEdicao(null);
        },
    });

    if (eventos.isLoading) return <SkeletonList count={5} variant="row" />;
    if (eventos.isError) return <ErrorState error={eventos.error} onRetry={() => eventos.refetch()} />;

    const lista = eventos.data ?? [];

    return (
        <>
            <p className="text-sm text-tertiary">
                {lista.length} eventos no catálogo. {lista.filter((e) => e.regra.enabled).length} ligados.
            </p>

            <div className="overflow-hidden rounded-xl bg-primary shadow-xs ring-1 ring-secondary ring-inset">
                {/* Celular: lista de cards */}
                <ul className="divide-y divide-secondary md:hidden">
                    {lista.map((evento) => (
                        <li key={evento.eventKey}>
                            <button
                                type="button"
                                onClick={() => setEmEdicao(evento)}
                                className="flex min-h-11 w-full flex-col gap-1.5 px-4 py-3 text-left outline-focus-ring hover:bg-primary_hover focus-visible:outline-2"
                            >
                                <span className="flex items-center justify-between gap-2">
                                    <span className={cx("text-sm font-medium", evento.regra.enabled ? "text-primary" : "text-quaternary line-through")}>
                                        {evento.rotulo}
                                    </span>
                                    <Badge size="sm" color={evento.regra.enabled ? "success" : "gray"} type="pill-color">
                                        {evento.regra.enabled ? "Ligado" : "Desligado"}
                                    </Badge>
                                </span>
                                <span className="flex flex-wrap gap-1">
                                    {evento.regra.canais.map((c) => (
                                        <span key={c} className="rounded bg-secondary px-1.5 py-0.5 text-xs text-secondary">
                                            {NOTIFICATION_CHANNEL_SHORT_LABELS[c]}
                                        </span>
                                    ))}
                                </span>
                                <span className="text-xs text-tertiary">
                                    {WINDOW_KIND_SHORT_LABELS[evento.regra.janela]} · {dedupeLabel(evento.regra.dedupeMin)}
                                </span>
                            </button>
                        </li>
                    ))}
                </ul>

                {/* Desktop: tabela */}
                <div className="hidden overflow-x-auto md:block">
                    <table className="w-full min-w-[860px] text-sm">
                        <thead>
                            <tr className="border-b border-secondary bg-secondary text-left text-xs font-semibold text-tertiary">
                                <th scope="col" className="px-4 py-3">Evento</th>
                                <th scope="col" className="px-4 py-3">Ligado</th>
                                <th scope="col" className="px-4 py-3">Canais</th>
                                <th scope="col" className="px-4 py-3">Papéis</th>
                                <th scope="col" className="px-4 py-3">Janela</th>
                                <th scope="col" className="px-4 py-3">Dedupe</th>
                                <th scope="col" className="px-4 py-3 text-right">Ação</th>
                            </tr>
                        </thead>
                        <tbody className="divide-y divide-secondary">
                            {lista.map((evento) => (
                                <tr key={evento.eventKey} className="align-top hover:bg-primary_hover">
                                    <td className="px-4 py-3">
                                        <p className="font-medium text-primary">{evento.rotulo}</p>
                                        <p className="font-mono text-xs text-tertiary">{evento.eventKey}</p>
                                        {evento.regra.marketing && <p className="text-xs text-brand-secondary">Marketing</p>}
                                    </td>
                                    <td className="px-4 py-3">
                                        <Badge size="sm" color={evento.regra.enabled ? "success" : "gray"} type="pill-color">
                                            {evento.regra.enabled ? "Sim" : "Não"}
                                        </Badge>
                                    </td>
                                    <td className="px-4 py-3">
                                        <div className="flex flex-wrap gap-1">
                                            {evento.regra.canais.map((c) => (
                                                <span key={c} className="rounded bg-secondary px-1.5 py-0.5 text-xs text-secondary">
                                                    {NOTIFICATION_CHANNEL_SHORT_LABELS[c]}
                                                </span>
                                            ))}
                                        </div>
                                    </td>
                                    <td className="px-4 py-3 text-tertiary">
                                        {evento.regra.papeis.length === 0 ? "—" : evento.regra.papeis.map((p) => USER_ROLE_LABELS[p]).join(", ")}
                                        {evento.regra.papeisFallback.length > 0 && (
                                            <p className="text-xs">
                                                senão: {evento.regra.papeisFallback.map((p) => USER_ROLE_LABELS[p]).join(", ")}
                                            </p>
                                        )}
                                    </td>
                                    <td className="px-4 py-3 text-tertiary">{WINDOW_KIND_SHORT_LABELS[evento.regra.janela]}</td>
                                    <td className="px-4 py-3 text-tertiary">{dedupeLabel(evento.regra.dedupeMin)}</td>
                                    <td className="px-4 py-3 text-right">
                                        <Button size="sm" color="tertiary" onClick={() => setEmEdicao(evento)}>
                                            Editar
                                        </Button>
                                    </td>
                                </tr>
                            ))}
                        </tbody>
                    </table>
                </div>
            </div>

            <RuleSlideout
                evento={emEdicao}
                onClose={() => setEmEdicao(null)}
                isSalvando={salvar.isPending}
                somenteLeitura={!can("mensagens.regras")}
                onSalvar={async (eventKey, payload) => {
                    await salvar.mutateAsync({ eventKey, payload });
                }}
            />
        </>
    );
}

// ───────────────────────── Fila ─────────────────────────

function AbaFila({ tenantId }: { tenantId: string | null }) {
    const queryClient = useQueryClient();
    const { can } = useAuth();
    const [status, setStatus] = useState<OutboxStatus | "">("");
    const [canal, setCanal] = useState("");
    const [de, setDe] = useState("");
    const [ate, setAte] = useState("");
    const [emAcao, setEmAcao] = useState<string | null>(null);
    const [detalhe, setDetalhe] = useState<FilaItem | null>(null);

    const filtros: FilaFiltros = useMemo(
        () => ({ status, canal: canal as FilaFiltros["canal"], de: de || undefined, ate: ate || undefined, pageSize: 50 }),
        [status, canal, de, ate],
    );

    const fila = useQuery({
        queryKey: mensagensKeys.fila(tenantId, filtros),
        queryFn: () => mensagensApi.fila(filtros),
        enabled: !!tenantId,
        // A fila anda sozinha (worker de 15 s): recarrega de minuto em minuto enquanto a tela está aberta.
        refetchInterval: 60_000,
    });

    const agir = async (item: FilaItem, acao: "reenviar" | "cancelar") => {
        setEmAcao(item.id);
        try {
            if (acao === "reenviar") await mensagensApi.reenviar(item.id);
            else await mensagensApi.cancelar(item.id);
            await queryClient.invalidateQueries({ queryKey: ["mensagens", tenantId] });
            notify.success(acao === "reenviar" ? "Mensagem reenviada para a fila" : "Mensagem cancelada");
        } catch (e) {
            notify.warning("Não deu para concluir", errorMessage(e));
        } finally {
            setEmAcao(null);
        }
    };

    const contadores = fila.data?.contadores;

    return (
        <div className="flex flex-col gap-4">
            {contadores && (
                <dl className="grid grid-cols-2 gap-3 sm:grid-cols-4">
                    {[
                        { rotulo: "Aguardando", valor: contadores.pendentes },
                        { rotulo: "Esperando a janela", valor: contadores.aguardandoJanela },
                        { rotulo: "Falhas (24 h)", valor: contadores.falhas24h },
                        { rotulo: "Não enviadas (24 h)", valor: contadores.suprimidas24h },
                    ].map((kpi) => (
                        <div key={kpi.rotulo} className="rounded-xl bg-primary p-3 shadow-xs ring-1 ring-secondary ring-inset">
                            <dt className="text-xs text-tertiary">{kpi.rotulo}</dt>
                            <dd className="text-display-xs font-semibold text-primary tabular-nums">{kpi.valor}</dd>
                        </div>
                    ))}
                </dl>
            )}

            <FilterBar
                aria-label="Filtrar a fila por status"
                options={STATUS_FILTROS.map((s) => ({ id: s.id, label: s.label }))}
                value={status}
                onChange={(id) => setStatus(id as OutboxStatus | "")}
            >
                <div className="flex flex-col gap-2 sm:flex-row sm:items-center">
                    <Select label="Canal" hideLabel size="sm" options={CANAL_FILTROS} value={canal} onChange={setCanal} />
                    <label className="flex items-center gap-2 text-xs text-tertiary">
                        De
                        <input
                            type="date"
                            value={de}
                            onChange={(e) => setDe(e.target.value)}
                            className="h-9 rounded-lg bg-primary px-2 text-sm text-primary ring-1 ring-primary ring-inset"
                        />
                    </label>
                    <label className="flex items-center gap-2 text-xs text-tertiary">
                        até
                        <input
                            type="date"
                            value={ate}
                            onChange={(e) => setAte(e.target.value)}
                            className="h-9 rounded-lg bg-primary px-2 text-sm text-primary ring-1 ring-primary ring-inset"
                        />
                    </label>
                </div>
            </FilterBar>

            {fila.isLoading && <SkeletonList count={6} variant="row" />}
            {fila.isError && <ErrorState error={fila.error} onRetry={() => fila.refetch()} />}

            {fila.data && fila.data.items.length === 0 && (
                <EmptyState
                    title={status || canal || de || ate ? "Nada encontrado com estes filtros" : "Nenhuma mensagem na fila"}
                    description={
                        status || canal || de || ate
                            ? "Tente limpar os filtros."
                            : "As mensagens aparecem aqui assim que a oficina avisar um cliente ou a equipe."
                    }
                    icon={MessageChatSquare}
                    action={
                        status || canal || de || ate
                            ? {
                                  label: "Limpar filtros",
                                  onClick: () => {
                                      setStatus("");
                                      setCanal("");
                                      setDe("");
                                      setAte("");
                                  },
                              }
                            : undefined
                    }
                />
            )}

            {fila.data && fila.data.items.length > 0 && (
                <>
                    <QueueTable
                        items={fila.data.items}
                        emAcao={emAcao}
                        podeAgir={can("mensagens.fila")}
                        onAbrir={setDetalhe}
                        onReenviar={(item) => agir(item, "reenviar")}
                        onCancelar={(item) => agir(item, "cancelar")}
                    />
                    {fila.data.total > fila.data.items.length && (
                        <p className="text-center text-xs text-tertiary">
                            Mostrando {fila.data.items.length} de {fila.data.total}. Use os filtros para achar o que procura.
                        </p>
                    )}
                </>
            )}

            <DetalheDaMensagem item={detalhe} tenantId={tenantId} onClose={() => setDetalhe(null)} />
        </div>
    );
}

function DetalheDaMensagem({ item, tenantId, onClose }: { item: FilaItem | null; tenantId: string | null; onClose: () => void }) {
    const detalhe = useQuery({
        queryKey: mensagensKeys.filaItem(tenantId, item?.id ?? ""),
        queryFn: () => mensagensApi.filaItem(item!.id),
        enabled: !!item,
    });

    return (
        <BottomSheet open={!!item} onClose={onClose} title={item?.eventRotulo ?? ""} description={item?.destino}>
            {item && (
                <div className="flex flex-col gap-4 py-1">
                    <div className="flex flex-wrap gap-2">
                        <Badge size="sm" color="gray" type="pill-color">
                            {item.statusRotulo}
                        </Badge>
                        <Badge size="sm" color="gray" type="pill-color">
                            {item.canalRotulo}
                        </Badge>
                        {item.marketing && (
                            <Badge size="sm" color="brand" type="pill-color">
                                Marketing
                            </Badge>
                        )}
                    </div>

                    {detalhe.isLoading && <SkeletonList count={1} variant="line" />}
                    {detalhe.data && (
                        <>
                            <div className="rounded-xl bg-secondary p-3">
                                <p className="text-sm whitespace-pre-wrap text-primary">{detalhe.data.corpo}</p>
                            </div>
                            {detalhe.data.erroBruto && (
                                <div>
                                    <p className="text-xs font-medium text-secondary">Erro do provedor</p>
                                    <p className="font-mono text-xs break-words text-tertiary">{detalhe.data.erroBruto}</p>
                                </div>
                            )}
                        </>
                    )}

                    <dl className="grid grid-cols-2 gap-3 text-sm">
                        <div>
                            <dt className="text-xs text-tertiary">Criada</dt>
                            <dd className="text-secondary">{new Date(item.criadaEm).toLocaleString("pt-BR")}</dd>
                        </div>
                        <div>
                            <dt className="text-xs text-tertiary">Agendada</dt>
                            <dd className="text-secondary">{new Date(item.agendadaPara).toLocaleString("pt-BR")}</dd>
                        </div>
                        <div>
                            <dt className="text-xs text-tertiary">Tentativas</dt>
                            <dd className="text-secondary tabular-nums">{item.tentativas}</dd>
                        </div>
                        <div>
                            <dt className="text-xs text-tertiary">Id no provedor</dt>
                            <dd className="font-mono text-xs break-all text-secondary">{item.providerMessageId ?? "—"}</dd>
                        </div>
                    </dl>
                </div>
            )}
        </BottomSheet>
    );
}
