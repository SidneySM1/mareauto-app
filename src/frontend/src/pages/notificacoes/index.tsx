// /notificacoes (TELAS §3.27; MSG-07): lista do sino, não lidas primeiro, agrupadas por dia,
// ícone por severidade, deep link obrigatório, "Marcar todas como lidas" e filtro por tipo.
import { useMemo, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Bell01, CheckDone01 } from "@untitledui/icons";
import { Link } from "react-router";
import { Button } from "@/components/base/buttons/button";
import { Select } from "@/components/base/select/select";
import { SeverityIcon, tempoRelativo } from "@/components/features/mensagens/notification-bell";
import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { errorMessage } from "@/lib/api";
import { type Notificacao, mensagensApi, mensagensKeys } from "@/lib/api/mensagens";
import { useAuth } from "@/lib/auth";
import { notify } from "@/lib/notify";
import { cx } from "@/utils/cx";

/** "Hoje", "Ontem" ou a data — cabeçalho de cada grupo. */
function rotuloDoDia(iso: string): string {
    const data = new Date(iso);
    const hoje = new Date();
    const ontem = new Date(hoje);
    ontem.setDate(hoje.getDate() - 1);

    const mesmoDia = (a: Date, b: Date) => a.toDateString() === b.toDateString();
    if (mesmoDia(data, hoje)) return "Hoje";
    if (mesmoDia(data, ontem)) return "Ontem";
    return data.toLocaleDateString("pt-BR", { day: "2-digit", month: "long" });
}

export default function NotificacoesPage() {
    const { tenant } = useAuth();
    const tenantId = tenant?.id ?? null;
    const queryClient = useQueryClient();
    const [eventKey, setEventKey] = useState("");
    const [marcandoTodas, setMarcandoTodas] = useState(false);

    const lista = useQuery({
        queryKey: mensagensKeys.notificacoes(tenantId, { eventKey: eventKey || undefined, page: 1 }),
        queryFn: () => mensagensApi.notificacoes({ eventKey: eventKey || undefined, page: 1, pageSize: 50 }),
        enabled: !!tenantId,
        refetchInterval: 60_000,
    });

    const invalidar = () => queryClient.invalidateQueries({ queryKey: ["notificacoes", tenantId] });

    const abrir = async (n: Notificacao) => {
        if (n.lidaEm) return;
        try {
            await mensagensApi.marcarLida(n.id);
            invalidar();
        } catch {
            // Falhar em marcar lida não pode atrapalhar a navegação pelo deep link.
        }
    };

    const marcarTodas = async () => {
        setMarcandoTodas(true);
        try {
            const r = await mensagensApi.marcarTodasLidas();
            invalidar();
            notify.success(r.marcadas === 1 ? "1 notificação marcada como lida" : `${r.marcadas} notificações marcadas como lidas`);
        } catch (e) {
            notify.warning("Não deu para marcar", errorMessage(e));
        } finally {
            setMarcandoTodas(false);
        }
    };

    // Não lidas primeiro (ordem do backend) e, dentro disso, agrupadas por dia.
    const grupos = useMemo(() => {
        const itens = lista.data?.items ?? [];
        const mapa = new Map<string, Notificacao[]>();
        for (const n of itens) {
            const chave = rotuloDoDia(n.criadaEm);
            const atual = mapa.get(chave) ?? [];
            atual.push(n);
            mapa.set(chave, atual);
        }
        return [...mapa.entries()];
    }, [lista.data]);

    const tipos = [
        { id: "", label: "Todos os tipos" },
        ...(lista.data?.tipos ?? []).map((t) => ({ id: t.eventKey, label: t.rotulo, supportingText: String(t.total) })),
    ];

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header>
                <h1 className="text-display-xs font-semibold text-primary">Notificações</h1>
                <p className="text-md text-tertiary">
                    {lista.data?.naoLidas
                        ? `${lista.data.naoLidas} não ${lista.data.naoLidas === 1 ? "lida" : "lidas"}. Toque para abrir onde a coisa aconteceu.`
                        : "Tudo lido. Toque em uma notificação para abrir onde a coisa aconteceu."}
                </p>
            </header>

            <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
                <div className="sm:w-72">
                    <Select label="Filtrar por tipo" hideLabel size="sm" options={tipos} value={eventKey} onChange={setEventKey} />
                </div>
                {(lista.data?.naoLidas ?? 0) > 0 && (
                    <Button color="secondary" size="md" iconLeading={CheckDone01} onClick={marcarTodas} isLoading={marcandoTodas}>
                        Marcar todas como lidas
                    </Button>
                )}
            </div>

            {lista.isLoading && <SkeletonList count={5} variant="row" />}
            {lista.isError && <ErrorState error={lista.error} onRetry={() => lista.refetch()} />}

            {lista.data && lista.data.items.length === 0 && (
                <EmptyState
                    title={eventKey ? "Nada encontrado com este filtro" : "Nenhuma notificação por aqui"}
                    description={
                        eventKey
                            ? "Tente limpar o filtro de tipo."
                            : "Você é avisado quando um veículo fica pronto, um orçamento é aprovado, uma peça chega e por aí vai."
                    }
                    icon={Bell01}
                    action={eventKey ? { label: "Limpar filtro", onClick: () => setEventKey("") } : undefined}
                />
            )}

            {grupos.map(([dia, itens]) => (
                <section key={dia} className="flex flex-col gap-2">
                    <h2 className="text-sm font-semibold text-secondary">{dia}</h2>
                    <ul className="divide-y divide-secondary overflow-hidden rounded-xl bg-primary shadow-xs ring-1 ring-secondary ring-inset">
                        {itens.map((n) => (
                            <li key={n.id}>
                                <Link
                                    to={n.link}
                                    onClick={() => void abrir(n)}
                                    className={cx(
                                        "flex min-h-11 items-start gap-3 px-4 py-3 outline-focus-ring hover:bg-primary_hover focus-visible:outline-2 focus-visible:-outline-offset-2",
                                        !n.lidaEm && "bg-brand-primary/40",
                                    )}
                                >
                                    <SeverityIcon severidade={n.severidade} className="mt-1" />
                                    <div className="min-w-0 flex-1">
                                        <p className={cx("text-sm text-primary", !n.lidaEm && "font-semibold")}>{n.titulo}</p>
                                        <p className="text-sm text-tertiary">{n.corpo}</p>
                                    </div>
                                    <span className="shrink-0 text-xs text-tertiary">{tempoRelativo(n.criadaEm)}</span>
                                </Link>
                            </li>
                        ))}
                    </ul>
                </section>
            ))}
        </div>
    );
}
