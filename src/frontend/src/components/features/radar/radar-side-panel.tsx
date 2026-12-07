// Painel lateral do desktop (TELAS §5.1): o histórico que responde "vale a pena ligar?".
//
// No celular o cartão é a tela inteira e este painel não existe — lá a evidência vem pelos chips.
// No PC da recepção sobra espaço à direita, e é onde fica o que o atendente precisa ter na frente
// antes de falar com o cliente: as últimas OS, o plano preventivo inteiro, as mensagens que já
// foram enviadas e as sugestões anteriores do mesmo veículo (incluindo as que não se aplicaram).
import { useState } from "react";
import { ArrowRight } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { EvidenceChip } from "@/components/features/radar/evidence-chip";
import { BrandLogo } from "@/components/shared/brand-logo";
import { PlateBadge } from "@/components/shared/plate-badge";
import { SkeletonList } from "@/components/shared/skeleton-list";
import type { CartaoDoRadar, DetalheDoRadar } from "@/lib/api/radar";
import { RADAR_PRIORITY_COLORS, radarStatusLabel } from "@/lib/labels/radar";
import { cx } from "@/utils/cx";

export interface RadarSidePanelProps {
    cartao: CartaoDoRadar;
    detalhe: DetalheDoRadar | null;
    carregando: boolean;
    onAbrirOs?: (osId: string) => void;
    onVerVeiculo?: () => void;
    className?: string;
}

type Aba = "veiculo" | "historico" | "evidencias";

const ABAS: { id: Aba; label: string }[] = [
    { id: "veiculo", label: "Veículo" },
    { id: "historico", label: "Histórico" },
    { id: "evidencias", label: "Evidências" },
];

function dataBr(iso: string | null | undefined) {
    if (!iso) return "—";
    const [ano, mes, dia] = iso.slice(0, 10).split("-");
    return dia && mes && ano ? `${dia}/${mes}/${ano}` : "—";
}

const moeda = (valor: number) => valor.toLocaleString("pt-BR", { style: "currency", currency: "BRL" });

export function RadarSidePanel({ cartao, detalhe, carregando, onAbrirOs, onVerVeiculo, className }: RadarSidePanelProps) {
    const [aba, setAba] = useState<Aba>("veiculo");
    const veiculo = cartao.veiculo;

    return (
        <aside className={cx("flex w-95 shrink-0 flex-col gap-4 overflow-y-auto border-l border-secondary bg-primary p-4", className)}>
            <header className="flex items-center gap-3">
                <BrandLogo brand={veiculo?.marca} src={veiculo?.logoUrl} size="md" />
                <div className="min-w-0 flex-1">
                    <p className="truncate text-md font-semibold text-primary">
                        {veiculo?.familia} {veiculo?.anoModelo}
                    </p>
                    <p className="truncate text-sm text-tertiary">{cartao.cliente?.nome}</p>
                </div>
                <PlateBadge plate={veiculo?.placa} format={veiculo?.formatoPlaca} size="sm" />
            </header>

            <div role="tablist" aria-label="Painel do veículo" className="flex gap-1 rounded-lg bg-secondary p-1">
                {ABAS.map((item) => (
                    <button
                        key={item.id}
                        type="button"
                        role="tab"
                        aria-selected={aba === item.id}
                        onClick={() => setAba(item.id)}
                        className={cx(
                            "min-h-9 flex-1 rounded-md px-2 text-sm font-medium outline-focus-ring transition focus-visible:outline-2",
                            aba === item.id ? "bg-primary text-primary shadow-xs" : "text-tertiary hover:text-secondary",
                        )}
                    >
                        {item.label}
                    </button>
                ))}
            </div>

            {carregando && !detalhe ? (
                <SkeletonList count={3} variant="line" />
            ) : (
                <div className="flex min-h-0 flex-col gap-4">
                    {aba === "veiculo" && (
                        <>
                            <dl className="flex flex-col gap-2 rounded-xl bg-secondary p-3">
                                <Linha rotulo="Modelo" valor={veiculo?.modelo ?? "—"} />
                                <Linha rotulo="Ano" valor={veiculo?.anoModelo ? String(veiculo.anoModelo) : "—"} />
                                <Linha rotulo="Cor" valor={veiculo?.cor ?? "—"} />
                                <Linha
                                    rotulo="Km"
                                    valor={
                                        cartao.kmEstimado
                                            ? `${cartao.kmEhEstimado ? "cerca de " : ""}${cartao.kmEstimado.toLocaleString("pt-BR")} km`
                                            : "—"
                                    }
                                />
                                <Linha rotulo="Serviços na oficina" valor={String(cartao.cliente?.totalOs ?? 0)} />
                                <Linha rotulo="Última visita" valor={dataBr(cartao.cliente?.ultimaVisitaEm)} />
                            </dl>

                            <section className="flex flex-col gap-2">
                                <h3 className="text-sm font-semibold text-secondary">Plano preventivo</h3>
                                {(detalhe?.plano?.length ?? 0) === 0 ? (
                                    <p className="text-sm text-tertiary">Sem plano calculado para este veículo.</p>
                                ) : (
                                    <ul className="flex flex-col gap-1.5">
                                        {detalhe!.plano.map((item) => (
                                            <li key={item.id} className="flex items-center justify-between gap-2 text-sm">
                                                <span className="min-w-0 truncate text-secondary">{item.tipo}</span>
                                                <Badge
                                                    size="sm"
                                                    color={
                                                        item.status === "Overdue"
                                                            ? "error"
                                                            : item.status === "DueSoon"
                                                              ? "warning"
                                                              : item.status === "NoRecord"
                                                                ? "gray"
                                                                : "success"
                                                    }
                                                >
                                                    {item.statusRotulo}
                                                </Badge>
                                            </li>
                                        ))}
                                    </ul>
                                )}
                            </section>

                            {onVerVeiculo && (
                                <Button color="secondary" size="md" className="min-h-11" iconTrailing={ArrowRight} onClick={onVerVeiculo}>
                                    Abrir ficha do veículo
                                </Button>
                            )}
                        </>
                    )}

                    {aba === "historico" && (
                        <>
                            <section className="flex flex-col gap-2">
                                <h3 className="text-sm font-semibold text-secondary">Últimas ordens de serviço</h3>
                                {(detalhe?.ultimasOs?.length ?? 0) === 0 ? (
                                    <p className="text-sm text-tertiary">Nenhuma OS registrada.</p>
                                ) : (
                                    <ul className="flex flex-col gap-2">
                                        {detalhe!.ultimasOs.map((os) => (
                                            <li key={os.id}>
                                                <button
                                                    type="button"
                                                    onClick={() => onAbrirOs?.(os.id)}
                                                    className="w-full rounded-lg bg-secondary p-3 text-left outline-focus-ring transition hover:bg-primary_hover focus-visible:outline-2"
                                                >
                                                    <span className="flex items-center justify-between gap-2">
                                                        <span className="text-sm font-medium text-primary">OS #{os.numero}</span>
                                                        <span className="text-xs text-tertiary">{dataBr(os.entregueEm)}</span>
                                                    </span>
                                                    <span className="mt-0.5 flex items-center justify-between gap-2">
                                                        <span className="truncate text-xs text-tertiary">{os.statusRotulo}</span>
                                                        {os.total > 0 && <span className="text-xs font-medium text-secondary">{moeda(os.total)}</span>}
                                                    </span>
                                                </button>
                                            </li>
                                        ))}
                                    </ul>
                                )}
                            </section>

                            <section className="flex flex-col gap-2">
                                <h3 className="text-sm font-semibold text-secondary">Mensagens enviadas</h3>
                                {(detalhe?.mensagens?.length ?? 0) === 0 ? (
                                    <p className="text-sm text-tertiary">Nenhuma mensagem para este cliente.</p>
                                ) : (
                                    <ul className="flex flex-col gap-2">
                                        {detalhe!.mensagens.map((m) => (
                                            <li key={m.id} className="rounded-lg bg-secondary p-3">
                                                <p className="flex items-center justify-between gap-2 text-xs text-tertiary">
                                                    <span className="truncate">{m.evento}</span>
                                                    <span>{m.enviadaEm ? dataBr(m.enviadaEm) : "na fila"}</span>
                                                </p>
                                                <p className="mt-1 line-clamp-3 text-sm text-secondary">{m.corpo}</p>
                                            </li>
                                        ))}
                                    </ul>
                                )}
                            </section>

                            <section className="flex flex-col gap-2">
                                <h3 className="text-sm font-semibold text-secondary">Sugestões anteriores</h3>
                                {(detalhe?.sugestoesAnteriores?.length ?? 0) === 0 ? (
                                    <p className="text-sm text-tertiary">Esta é a primeira sugestão deste veículo.</p>
                                ) : (
                                    <ul className="flex flex-col gap-2">
                                        {detalhe!.sugestoesAnteriores.map((s) => (
                                            <li key={s.id} className="rounded-lg bg-secondary p-3">
                                                <p className="flex items-center justify-between gap-2">
                                                    <Badge size="sm" color={RADAR_PRIORITY_COLORS[s.prioridade]}>
                                                        {radarStatusLabel(s.status)}
                                                    </Badge>
                                                    <span className="text-xs text-tertiary">{dataBr(s.geradaEm)}</span>
                                                </p>
                                                <p className="mt-1 line-clamp-2 text-sm text-secondary">{s.headline}</p>
                                            </li>
                                        ))}
                                    </ul>
                                )}
                            </section>
                        </>
                    )}

                    {aba === "evidencias" && (
                        <section className="flex flex-col gap-3">
                            <h3 className="text-sm font-semibold text-secondary">
                                {cartao.sinais.length} {cartao.sinais.length === 1 ? "sinal detectado" : "sinais detectados"}
                            </h3>
                            <ul className="flex flex-col gap-3">
                                {cartao.sinais.map((sinal) => (
                                    <li key={`${sinal.code}-${sinal.sourceEntityId ?? ""}`} className="flex flex-col gap-1.5 rounded-xl bg-secondary p-3">
                                        <p className="text-sm font-medium text-primary">{sinal.label}</p>
                                        {sinal.detail && <p className="text-sm text-tertiary">{sinal.detail}</p>}
                                        <p className="text-xs text-quaternary">
                                            {sinal.origemRotulo}
                                            {sinal.sourceLabel ? ` · ${sinal.sourceLabel}` : ""}
                                        </p>
                                        <div className="mt-1">
                                            <EvidenceChip sinal={sinal} onAbrirOs={onAbrirOs} />
                                        </div>
                                    </li>
                                ))}
                            </ul>
                        </section>
                    )}
                </div>
            )}
        </aside>
    );
}

function Linha({ rotulo, valor }: { rotulo: string; valor: string }) {
    return (
        <div className="flex items-start justify-between gap-3">
            <dt className="text-sm text-tertiary">{rotulo}</dt>
            <dd className="max-w-45 truncate text-right text-sm font-medium text-primary">{valor}</dd>
        </div>
    );
}
