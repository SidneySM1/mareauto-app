// Card do pátio (TELAS §3.3). Esta é a tela de oficina: o mecânico está de pé, de luva, com o
// celular numa bancada suja, e precisa decidir em um toque.
//
// Por isso: UM botão primário de 56 px com a próxima ação certa (o SERVIDOR decide qual — API §9
// `acaoPrimaria`), pouca informação por card (placa, modelo, cliente, queixa em 2 linhas, prazo,
// itens, peças), nada dependendo de hover e o resto das ações escondido no menu "…".
import type { FC } from "react";
import { AlertTriangle, Camera01, ClipboardCheck, Clock, DotsVertical, Package, Phone, Play, User01 } from "@untitledui/icons";
import { Dropdown } from "@/components/base/dropdown/dropdown";
import { Button } from "@/components/base/buttons/button";
import { BrandLogo } from "@/components/shared/brand-logo";
import { PlateBadge } from "@/components/shared/plate-badge";
import { StatusBadge } from "@/components/shared/status-badge";
import { Stopwatch } from "@/components/shared/stopwatch";
import type { AcaoPatio, PatioCard as PatioCardDados } from "@/lib/api/execucao";
import { duracaoLabel, progressoLabel } from "@/lib/labels/execucao";
import { prazoRelativo } from "@/lib/labels/os";
import { cx } from "@/utils/cx";

export interface PatioCardProps {
    card: PatioCardDados;
    /** Executa a ação primária (a tela decide o que cada uma faz). */
    onAcao: (acao: AcaoPatio) => void;
    onPedirPeca: () => void;
    onChecklist: () => void;
    onFotos: () => void;
    onAbrirOs: () => void;
    /** Telefone liberado (`clientes.telefone_completo`): mostra Ligar/WhatsApp. */
    telefone?: string | null;
    isBusy?: boolean;
    /** Esconde as ações (recepção em leitura, gerente vendo o card de outra pessoa). */
    readOnly?: boolean;
    className?: string;
}

const ICONE_DA_ACAO: Record<AcaoPatio, FC<{ className?: string }> | undefined> = {
    iniciar: Play,
    pausar: undefined,
    retomar: Play,
    marcar_pronto: ClipboardCheck,
    ver: undefined,
};

export function PatioCard({
    card,
    onAcao,
    onPedirPeca,
    onChecklist,
    onFotos,
    onAbrirOs,
    telefone,
    isBusy,
    readOnly,
    className,
}: PatioCardProps) {
    const { os, cronometro, itensResumo, pedidosPeca } = card;
    const atrasada = os.atrasada;
    const emExecucao = os.status === "InProgress";

    return (
        <article
            className={cx(
                "flex flex-col gap-3 rounded-2xl bg-primary p-4 shadow-xs ring-1 ring-secondary ring-inset",
                atrasada && "ring-error",
                emExecucao && !atrasada && "ring-brand",
                className,
            )}
        >
            {/* Identificação: placa grande e modelo — é como o mecânico reconhece o carro no pátio */}
            <header className="flex items-start justify-between gap-3">
                <div className="flex min-w-0 items-center gap-3">
                    <BrandLogo brand={os.veiculo.marca} src={os.veiculo.logoUrl} size="md" />
                    <div className="min-w-0">
                        <div className="flex items-center gap-2">
                            <PlateBadge plate={os.veiculo.placa} format={os.veiculo.formatoPlaca} size="md" />
                            <span className="shrink-0 text-xs text-quaternary tabular-nums">#{os.numero}</span>
                        </div>
                        <p className="mt-1 truncate text-md font-semibold text-primary">
                            {os.veiculo.familia || os.veiculo.modelo}
                            {os.veiculo.anoModelo ? ` · ${os.veiculo.anoModelo}` : ""}
                        </p>
                    </div>
                </div>
                <StatusBadge status={os.status} size="sm" />
            </header>

            {/* Cliente e contato */}
            <div className="flex items-center justify-between gap-2">
                <p className="min-w-0 truncate text-sm text-tertiary">{os.cliente.nome}</p>
                {telefone && (
                    <div className="flex shrink-0 gap-1.5">
                        <Button
                            size="sm"
                            color="tertiary"
                            href={`tel:${telefone}`}
                            iconLeading={Phone}
                            aria-label={`Ligar para ${os.cliente.nome}`}
                            className="min-h-11 min-w-11"
                        />
                        {os.cliente.temWhatsApp && (
                            <Button
                                size="sm"
                                color="tertiary"
                                href={`https://wa.me/${telefone.replace(/\D/g, "")}`}
                                target="_blank"
                                rel="noreferrer"
                                className="min-h-11"
                            >
                                WhatsApp
                            </Button>
                        )}
                    </div>
                )}
            </div>

            {/* Queixa: duas linhas, nas palavras do cliente */}
            {card.queixa && <p className="line-clamp-2 text-sm text-secondary">{card.queixa}</p>}

            {/* Sinais lidos de longe */}
            <div className="flex flex-wrap items-center gap-1.5">
                {os.clienteAguardando && (
                    <Marca tom="warning" icone={User01}>
                        Cliente aguardando
                    </Marca>
                )}
                {atrasada && (
                    <Marca tom="error" icone={AlertTriangle}>
                        Atrasada
                    </Marca>
                )}
                {pedidosPeca.abertos > 0 && (
                    <Marca tom={pedidosPeca.bloqueantes > 0 ? "error" : "brand"} icone={Package}>
                        {pedidosPeca.abertos === 1 ? "1 peça pedida" : `${pedidosPeca.abertos} peças pedidas`}
                    </Marca>
                )}
                {itensResumo.total > 0 && (
                    <Marca tom="neutro" icone={ClipboardCheck}>
                        {progressoLabel(itensResumo.concluidos, itensResumo.total)} itens
                    </Marca>
                )}
                <span className={cx("ml-auto flex items-center gap-1 text-xs", atrasada ? "text-error-primary" : "text-tertiary")}>
                    <Clock className="size-3.5 shrink-0" />
                    {prazoRelativo(os.prazo)}
                </span>
            </div>

            {/* Cronômetro só quando é esta pessoa que está com o carro */}
            {cronometro.ativo && (
                <Stopwatch
                    startedAt={cronometro.inicioEm}
                    accumulatedMinutes={cronometro.minutosAcumulados}
                    readOnly
                />
            )}
            {!cronometro.ativo && cronometro.minutosAcumulados > 0 && (
                <p className="text-xs text-tertiary">{duracaoLabel(cronometro.minutosAcumulados)} apontados</p>
            )}

            {/* Uma ação primária grande + o resto no menu */}
            {!readOnly && (
                <footer className="flex items-center gap-2">
                    <Button
                        size="lg"
                        color={card.acaoPrimaria === "pausar" ? "secondary" : "primary"}
                        className="min-h-14 flex-1"
                        iconLeading={ICONE_DA_ACAO[card.acaoPrimaria]}
                        isLoading={isBusy}
                        onClick={() => onAcao(card.acaoPrimaria)}
                    >
                        {card.acaoPrimariaRotulo}
                    </Button>

                    <Dropdown.Root>
                        {/* Alvo de 56 px: o menu também é tocado com a mão suja */}
                        <Dropdown.DotsButton className="flex size-14 items-center justify-center" />
                        <Dropdown.Popover className="w-min">
                            <Dropdown.Menu
                                onAction={(key) => {
                                    if (key === "peca") onPedirPeca();
                                    else if (key === "checklist") onChecklist();
                                    else if (key === "fotos") onFotos();
                                    else onAbrirOs();
                                }}
                            >
                                <Dropdown.Item id="peca" icon={Package} label="Pedir peça" />
                                <Dropdown.Item id="checklist" icon={ClipboardCheck} label="Checklist" />
                                <Dropdown.Item id="fotos" icon={Camera01} label="Fotos" />
                                <Dropdown.Item id="os" icon={DotsVertical} label="Abrir OS" />
                            </Dropdown.Menu>
                        </Dropdown.Popover>
                    </Dropdown.Root>
                </footer>
            )}
        </article>
    );
}

const TONS = {
    warning: "bg-warning-primary text-warning-primary",
    error: "bg-error-primary text-error-primary",
    brand: "bg-brand-primary text-brand-secondary",
    neutro: "bg-secondary text-secondary",
} as const;

function Marca({ tom, icone: Icone, children }: { tom: keyof typeof TONS; icone: FC<{ className?: string }>; children: React.ReactNode }) {
    return (
        <span className={cx("flex items-center gap-1 rounded-full px-2 py-0.5 text-xs font-medium", TONS[tom])}>
            <Icone className="size-3.5 shrink-0" />
            {children}
        </span>
    );
}
