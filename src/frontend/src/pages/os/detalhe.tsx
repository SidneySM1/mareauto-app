// /os/:id · Detalhe da OS (TELAS §3.6, OS-07) — o painel de controle de um carro na oficina.
//
// Abas: as PRÓPRIAS (Resumo, Fotos, Histórico, Mensagens) mais as REGISTRADAS por outros módulos via
// `useOsTabs()` (orçamento 20, execução 30, financeiro 70, garantias 80). Esta tela NÃO importa
// nenhum módulo: aba não registrada simplesmente não aparece (PLANO §3.23).
//
// Ação primária por status + menu "…": a tela sugere pelo status (`ACAO_PRIMARIA`) mas só mostra o
// que o servidor autorizou em `transicoesPermitidas`/`acoesPermitidas`.
import type { ReactNode } from "react";
import { useMemo, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { AlertTriangle, BookOpen01, ClipboardCheck, Clock, FileCheck02, MessageChatCircle, Phone, Printer, Share07 } from "@untitledui/icons";
import { useNavigate, useParams, useSearchParams } from "react-router";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Dropdown } from "@/components/base/dropdown/dropdown";
import { SelosDoCliente } from "@/components/features/niveis/selo-de-nivel";
import { AbaFotos } from "@/components/features/os/abas/fotos";
import { AbaHistorico } from "@/components/features/os/abas/historico";
import { AbaMensagens } from "@/components/features/os/abas/mensagens";
import { AbaResumo } from "@/components/features/os/abas/resumo";
import { TransicaoSheet } from "@/components/features/os/transicao-sheet";
import { ManuaisSheet } from "@/components/features/tecnico/manuais-sheet";
import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { PlateBadge } from "@/components/shared/plate-badge";
import { SkeletonCard } from "@/components/shared/skeleton-card";
import { StatusBadge } from "@/components/shared/status-badge";
import { StatusStepper } from "@/components/shared/status-stepper";
import { Timeline } from "@/components/shared/timeline";
import { VehiclePreview } from "@/components/shared/vehicle-preview";
import { ApiError } from "@/lib/api";
import { type OsDetalhe, osApi, osKeys } from "@/lib/api/os";
import type { ServiceOrderStatus } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { SERVICE_ORDER_ORIGIN_LABELS } from "@/lib/labels/base";
import { ACAO_PRIMARIA, cancelReasonLabel, dataHora, moneyLabel, prazoRelativo } from "@/lib/labels/os";
import { useOsTabs } from "@/lib/os-extensions";
import { cx } from "@/utils/cx";

/** Abas do próprio módulo `os`; as de fora entram por `useOsTabs()` e são mescladas pela ordem. */
const ABAS_PROPRIAS = [
    { key: "resumo", label: "Resumo", order: 10 },
    { key: "fotos", label: "Fotos", order: 40 },
    { key: "historico", label: "Histórico", order: 50 },
    { key: "mensagens", label: "Mensagens", order: 60 },
] as const;

export default function OsDetalhePage() {
    const { id = "" } = useParams();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const { tenant, can, user } = useAuth();
    const [params, setParams] = useSearchParams();
    const [transicao, setTransicao] = useState<ServiceOrderStatus | null>(null);
    const [manuaisAberto, setManuaisAberto] = useState(false);

    const consulta = useQuery({
        queryKey: osKeys.detalhe(tenant?.id, id),
        queryFn: () => osApi.obter(id),
        enabled: !!id,
        retry: (tentativas, erro) => !(erro instanceof ApiError && erro.status === 404) && tentativas < 2,
    });

    const detalhe = consulta.data;
    const os = detalhe?.os;

    // `p` da matriz de permissões: mecânico só mexe na OS atribuída a ele.
    const ctx = useMemo(() => ({ isOwnRecord: !os?.mecanico || os.mecanico.id === user?.id }), [os?.mecanico, user?.id]);
    const abasRegistradas = useOsTabs(ctx);

    const abas = useMemo(() => {
        const minhas = ABAS_PROPRIAS.map((a) => ({ key: a.key, label: a.label, order: a.order, element: null as ReactNode }));
        const externas = abasRegistradas.map((a) => ({ key: a.key, label: a.label, order: a.order, element: a.element }));
        return [...minhas, ...externas].sort((a, b) => a.order - b.order || a.key.localeCompare(b.key));
    }, [abasRegistradas]);

    const abaAtual = params.get("aba") && abas.some((a) => a.key === params.get("aba")) ? params.get("aba")! : "resumo";

    function trocarAba(key: string) {
        const proximo = new URLSearchParams(params);
        if (key === "resumo") proximo.delete("aba");
        else proximo.set("aba", key);
        setParams(proximo, { replace: true });
    }

    if (consulta.isError) {
        const naoAchou = consulta.error instanceof ApiError && consulta.error.status === 404;
        return (
            <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
                {naoAchou ? (
                    <EmptyState
                        icon={ClipboardCheck}
                        title="OS não encontrada"
                        description="O número pode ter mudado ou a OS foi de outra oficina."
                        action={{ label: "Ver as ordens de serviço", href: "/os" }}
                    />
                ) : (
                    <ErrorState error={consulta.error} onRetry={() => consulta.refetch()} isRetrying={consulta.isFetching} />
                )}
            </div>
        );
    }

    if (consulta.isLoading || !detalhe || !os) {
        return (
            <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
                <SkeletonCard lines={3} media="left" chips={3} buttons={2} />
                <SkeletonCard lines={5} />
            </div>
        );
    }

    const telefone = os.cliente.telefone ?? os.cliente.telefoneMascarado;
    const podeLigar = !!os.cliente.telefone && can("clientes.telefone_completo");
    const acaoPrimaria = ACAO_PRIMARIA[os.status];
    const podeEditarFotos = can("os.ver", ctx) && os.status !== "Delivered" && os.status !== "Cancelled";

    /** A ação primária só aparece quando o servidor concorda. */
    const acaoLiberada =
        !!acaoPrimaria &&
        (acaoPrimaria.para ? detalhe.transicoesPermitidas.includes(acaoPrimaria.para) : detalhe.acoesPermitidas.includes(acaoPrimaria.key)) &&
        (!acaoPrimaria.permission || can(acaoPrimaria.permission, ctx));

    function executarAcaoPrimaria() {
        if (!acaoPrimaria) return;
        switch (acaoPrimaria.key) {
            case "dar_entrada":
                navigate(`/os/nova?os=${os!.id}`);
                return;
            case "orcar":
                navigate(`/os/${os!.id}/orcamento`);
                return;
            case "entregar":
                navigate(`/os/${os!.id}/entrega`);
                return;
            case "imprimir":
                navigate(`/os/${os!.id}/imprimir`);
                return;
            default:
                if (acaoPrimaria.para) setTransicao(acaoPrimaria.para);
        }
    }

    return (
        <div className="flex flex-col gap-5 px-4 py-6 lg:px-8">
            {/* ── Cabeçalho ───────────────────────────────────────────────── */}
            <header className="flex flex-col gap-4">
                <div className="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
                    <div className="flex min-w-0 gap-3">
                        <VehiclePreview
                            brand={os.veiculo.marca}
                            modelFamily={os.veiculo.familia}
                            year={os.veiculo.anoModelo}
                            imageUrl={os.veiculo.imagemUrl}
                            logoUrl={os.veiculo.logoUrl}
                            category={os.veiculo.categoria}
                            size="sm"
                            className="hidden w-28 shrink-0 sm:block"
                        />
                        <div className="flex min-w-0 flex-col gap-1.5">
                            <div className="flex flex-wrap items-center gap-2">
                                <h1 className="text-display-xs font-semibold text-primary tabular-nums">OS #{os.numero}</h1>
                                <StatusBadge status={os.status} size="lg" />
                            </div>
                            <div className="flex flex-wrap items-center gap-2">
                                <PlateBadge plate={os.veiculo.placa} format={os.veiculo.formatoPlaca} size="sm" />
                                <span className="truncate text-md text-secondary">
                                    {os.veiculo.marca} {os.veiculo.familia}
                                    {os.veiculo.anoModelo ? ` ${os.veiculo.anoModelo}` : ""}
                                </span>
                            </div>
                            {/* Cliente, telefone e o SELO DE NÍVEL do cabeçalho (NIVEIS §1.5;
                                API §25). `md` porque é cabeçalho; `flex-wrap` para o selo descer em
                                390 px em vez de empurrar o telefone para fora. */}
                            <p className="flex min-w-0 flex-wrap items-center gap-x-2 gap-y-1 text-md text-tertiary">
                                <span className="min-w-0 truncate">
                                    {os.cliente.nome}
                                    {telefone ? ` · ${telefone}` : ""}
                                </span>
                                <SelosDoCliente selo={os.cliente.selo} nomeVip={os.cliente.selo?.vipNome} corVip={os.cliente.selo?.vipCor} size="md" />
                            </p>

                            <div className="flex flex-wrap items-center gap-1.5">
                                {os.clienteAguardando && (
                                    <Badge size="sm" color="warning" type="pill-color">
                                        Cliente aguardando
                                    </Badge>
                                )}
                                {os.temOrcamentoPendente && (
                                    <Badge size="sm" color="brand" type="pill-color">
                                        Orçamento pendente
                                    </Badge>
                                )}
                                {os.checkInIncompleto && (
                                    <Badge size="sm" color="warning" type="pill-color">
                                        Check-in incompleto
                                    </Badge>
                                )}
                                {os.origem !== "WalkIn" && (
                                    <Badge size="sm" color="gray" type="modern">
                                        {SERVICE_ORDER_ORIGIN_LABELS[os.origem]}
                                    </Badge>
                                )}
                                {os.total > 0 && (
                                    <Badge size="sm" color="gray" type="modern">
                                        {moneyLabel(os.total)}
                                    </Badge>
                                )}
                                <span className={cx("flex items-center gap-1 text-sm", os.atrasada ? "text-error-primary" : "text-tertiary")}>
                                    <Clock className="size-4 shrink-0" />
                                    {prazoRelativo(os.prazo)}
                                </span>
                            </div>
                        </div>
                    </div>

                    {/* Atalhos do cliente: ligar e WhatsApp são o que a recepção mais usa. */}
                    <div className="flex shrink-0 flex-wrap gap-2">
                        {podeLigar && (
                            <Button size="md" color="secondary" className="min-h-11" iconLeading={Phone} href={`tel:+${os.cliente.telefone}`}>
                                Ligar
                            </Button>
                        )}
                        {podeLigar && os.cliente.temWhatsApp && (
                            <Button
                                size="md"
                                color="secondary"
                                className="min-h-11"
                                iconLeading={MessageChatCircle}
                                href={`https://wa.me/${os.cliente.telefone}`}
                            >
                                WhatsApp
                            </Button>
                        )}
                        {/* Biblioteca técnica (API §26): abre a gaveta já com O CARRO DESTA OS. O
                            ganho sobre buscar à mão é não digitar "Honda Civic 2008" com a chave de
                            roda na outra mão — por isso o botão mora aqui, e não só no menu lateral.
                            `tecnico.ver` é de todo mundo na oficina, inclusive do auxiliar. */}
                        {can("tecnico.ver") && (
                            <Button size="md" color="secondary" className="min-h-11" iconLeading={BookOpen01} onClick={() => setManuaisAberto(true)}>
                                Manuais e diagramas
                            </Button>
                        )}
                        <Button size="md" color="secondary" className="min-h-11" iconLeading={Printer} href={`/os/${os.id}/imprimir`}>
                            Imprimir
                        </Button>
                    </div>
                </div>

                <StatusStepper
                    status={os.status}
                    className="hidden lg:flex"
                    datas={{ CheckedIn: os.recebidaEm, Ready: os.prontaEm, Delivered: os.entregueEm }}
                />
                <StatusStepper status={os.status} compact className="lg:hidden" />

                {os.status === "Cancelled" && os.motivoCancelamento && (
                    <p className="flex items-start gap-2 rounded-lg bg-error-primary px-3 py-2 text-sm text-error-primary">
                        <AlertTriangle className="mt-0.5 size-4 shrink-0" />
                        Cancelada em {dataHora(os.canceladaEm)} · {cancelReasonLabel(os.motivoCancelamento)}
                    </p>
                )}

                {os.checkInIncompleto && can("os.checkin", ctx) && (
                    <div className="flex flex-col gap-2 rounded-xl bg-warning-primary p-3 sm:flex-row sm:items-center sm:justify-between">
                        <p className="text-sm text-warning-primary">O check-in deste carro está incompleto.</p>
                        <Button size="md" color="secondary" className="min-h-11" iconLeading={FileCheck02} href={`/os/${os.id}/checkin`}>
                            Completar check-in
                        </Button>
                    </div>
                )}
            </header>

            {/* ── Ação primária + menu ────────────────────────────────────── */}
            <div className="sticky top-0 z-20 -mx-4 flex items-center gap-2 border-b border-secondary bg-primary px-4 py-2 lg:-mx-8 lg:px-8">
                {acaoLiberada && acaoPrimaria ? (
                    <Button size="xl" className="min-h-14 flex-1 sm:min-h-12 sm:flex-none sm:px-8" onClick={executarAcaoPrimaria}>
                        {acaoPrimaria.label}
                    </Button>
                ) : (
                    <span className="flex-1 text-sm text-tertiary">Sem ação pendente para você nesta etapa.</span>
                )}

                {detalhe.transicoesPermitidas.length > 0 && (
                    <Dropdown.Root>
                        <Dropdown.DotsButton aria-label="Mais ações" />
                        <Dropdown.Popover className="w-min">
                            <Dropdown.Menu onAction={(key) => setTransicao(String(key) as ServiceOrderStatus)}>
                                {detalhe.transicoesPermitidas.map((status) => (
                                    <Dropdown.Item key={status} id={status}>
                                        <span className="pr-4">Mudar para {statusCurto(status)}</span>
                                    </Dropdown.Item>
                                ))}
                            </Dropdown.Menu>
                        </Dropdown.Popover>
                    </Dropdown.Root>
                )}
            </div>

            {/* ── Abas ────────────────────────────────────────────────────── */}
            <div className="-mx-4 flex gap-1 overflow-x-auto px-4 lg:mx-0 lg:px-0" role="tablist" aria-label="Seções da OS">
                {abas.map((aba) => (
                    <button
                        key={aba.key}
                        type="button"
                        role="tab"
                        aria-selected={abaAtual === aba.key}
                        onClick={() => trocarAba(aba.key)}
                        className={cx(
                            "min-h-11 shrink-0 rounded-lg px-3 text-sm font-semibold whitespace-nowrap outline-focus-ring focus-visible:outline-2",
                            abaAtual === aba.key ? "bg-brand-primary text-brand-secondary" : "text-tertiary hover:bg-secondary",
                        )}
                    >
                        {aba.label}
                    </button>
                ))}
            </div>

            <div className="flex flex-col gap-5 lg:flex-row lg:items-start">
                <div className="min-w-0 flex-1" role="tabpanel">
                    <ConteudoDaAba abaAtual={abaAtual} detalhe={detalhe} abas={abas} podeEditarFotos={podeEditarFotos} />
                </div>

                {/* Painel lateral do desktop: a linha do tempo resumida e os próximos passos. */}
                <aside className="hidden w-80 shrink-0 flex-col gap-4 lg:flex">
                    <section className="flex flex-col gap-3 rounded-xl bg-primary p-4 ring-1 ring-secondary ring-inset">
                        <h3 className="text-sm font-semibold text-primary">Últimos acontecimentos</h3>
                        <TimelineLateral osId={os.id} />
                    </section>

                    {detalhe.linkPublico && (
                        <section className="flex flex-col gap-2 rounded-xl bg-primary p-4 ring-1 ring-secondary ring-inset">
                            <h3 className="text-sm font-semibold text-primary">Link do cliente</h3>
                            <p className="text-xs break-all text-tertiary">{detalhe.linkPublico}</p>
                            <Button size="sm" color="secondary" className="min-h-11" iconLeading={Share07} href={detalhe.linkPublico} target="_blank">
                                Abrir como o cliente vê
                            </Button>
                        </section>
                    )}
                </aside>
            </div>

            {/* A gaveta recebe o veículo em dado PURO (ela abre também da ficha do veículo e de um
                carro que ainda não existe). ATENÇÃO ao nome: a prop é `ano`, e o `VeiculoResumo`
                traz `anoModelo`. */}
            <ManuaisSheet
                isOpen={manuaisAberto}
                onClose={() => setManuaisAberto(false)}
                veiculoId={os.veiculo?.id}
                veiculo={{
                    marca: os.veiculo?.marca,
                    familia: os.veiculo?.familia,
                    modelo: os.veiculo?.modelo,
                    ano: os.veiculo?.anoModelo,
                    categoria: os.veiculo?.categoria,
                    placaFormatada: os.veiculo?.placaFormatada,
                }}
            />

            <TransicaoSheet
                open={!!transicao}
                onClose={() => setTransicao(null)}
                osId={os.id}
                osNumero={os.numero}
                de={os.status}
                para={transicao}
                rowVersion={os.rowVersion}
                onConcluido={() => {
                    queryClient.invalidateQueries({ queryKey: osKeys.todas(tenant?.id) });
                }}
            />
        </div>
    );
}

function ConteudoDaAba({
    abaAtual,
    detalhe,
    abas,
    podeEditarFotos,
}: {
    abaAtual: string;
    detalhe: OsDetalhe;
    abas: { key: string; element: ReactNode }[];
    podeEditarFotos: boolean;
}) {
    if (abaAtual === "resumo") return <AbaResumo detalhe={detalhe} />;
    if (abaAtual === "fotos") return <AbaFotos detalhe={detalhe} podeEditar={podeEditarFotos} />;
    if (abaAtual === "historico") return <AbaHistorico osId={detalhe.os.id} />;
    if (abaAtual === "mensagens") return <AbaMensagens detalhe={detalhe} />;
    // Aba de outro módulo: o conteúdo é o `element` registrado; o id vem da rota, não de props.
    const externa = abas.find((a) => a.key === abaAtual);
    return <>{externa?.element ?? null}</>;
}

function TimelineLateral({ osId }: { osId: string }) {
    const { tenant } = useAuth();
    const consulta = useQuery({
        queryKey: osKeys.timeline(tenant?.id, osId),
        queryFn: () => osApi.timeline(osId),
    });

    if (consulta.isLoading) return <SkeletonCard lines={3} />;
    if (consulta.isError) return <p className="text-sm text-tertiary">Não deu para carregar o histórico.</p>;
    return <Timeline items={consulta.data ?? []} limit={5} emptyLabel="Nada ainda." />;
}

/** Rótulo curto para o menu "…" (o texto completo já está no selo de status). */
function statusCurto(status: ServiceOrderStatus) {
    const curtos: Partial<Record<ServiceOrderStatus, string>> = {
        CheckedIn: "Recebido",
        Diagnosing: "Em diagnóstico",
        QuoteSent: "Orçamento enviado",
        Approved: "Aprovado",
        InProgress: "Em execução",
        WaitingParts: "Aguardando peças",
        Ready: "Pronto",
        Delivered: "Entregue",
        Cancelled: "Cancelado",
        Scheduled: "Agendado",
        Contact: "Contato",
    };
    return curtos[status] ?? status;
}
