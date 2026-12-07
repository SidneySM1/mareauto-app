// Um lembrete em formato de card. É o mesmo componente no celular (dentro do MobileList de
// `/lembretes`) e na ficha do cliente, para a informação não mudar de lugar entre as duas telas.
//
// A hierarquia é a da pergunta de quem vai ligar: POR QUE este contato (o motivo em negrito),
// PARA QUEM (cliente e carro), QUANDO (hoje / atrasado 3 dias) e O QUE ACONTECEU com a mensagem.
// Essa última linha é a que mais importa e costuma faltar: um lembrete cuja mensagem foi SUPRIMIDA
// continua na fila, e sem dizer o motivo ("cliente sem opt-in") a recepção fica reenviando em vão.
import { AlertTriangle, Calendar, CheckCircle, Clock, MessageChatCircle, Send01, XClose } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Checkbox } from "@/components/base/checkbox/checkbox";
import { PlateBadge } from "@/components/shared/plate-badge";
import { Can } from "@/components/shared/role-gate";
import type { LembreteItem } from "@/lib/api/lembretes";
import {
    horaDeLembrete,
    REMINDER_STATUS_COLORS,
    REMINDER_TYPE_CHIPS,
    tomDoVencimentoDeLembrete,
} from "@/lib/labels/lembretes";
import { cx } from "@/utils/cx";

const TOM_DO_VENCIMENTO = {
    default: "font-medium text-primary",
    warning: "font-medium text-warning-primary",
    muted: "text-tertiary",
} as const;

export interface LembreteCardProps {
    lembrete: LembreteItem;
    /** Seleção múltipla do "Enviar em lote"; ausente esconde a caixa. */
    selecionado?: boolean;
    onSelecionar?: (lembrete: LembreteItem, selecionado: boolean) => void;
    onEnviar?: (lembrete: LembreteItem) => void;
    onAdiar?: (lembrete: LembreteItem) => void;
    onConcluir?: (lembrete: LembreteItem) => void;
    onCancelar?: (lembrete: LembreteItem) => void;
    /** Mostra cliente e veículo (na ficha do cliente o cabeçalho já diz de quem é). */
    mostrarCliente?: boolean;
    /** Desabilita as ações enquanto uma mutação deste item está em voo. */
    ocupado?: boolean;
    className?: string;
}

export function LembreteCard({
    lembrete,
    selecionado,
    onSelecionar,
    onEnviar,
    onAdiar,
    onConcluir,
    onCancelar,
    mostrarCliente = true,
    ocupado,
    className,
}: LembreteCardProps) {
    const tom = TOM_DO_VENCIMENTO[tomDoVencimentoDeLembrete(lembrete.diasAteVencer)];
    const naFila = lembrete.status === "Pending" || lembrete.status === "Snoozed";
    const podeSelecionar = !!onSelecionar && lembrete.podeEnviar;

    return (
        <div className={cx("flex min-w-0 flex-col gap-3 rounded-xl bg-primary p-4 ring-1 ring-secondary ring-inset", className)}>
            <div className="flex min-w-0 items-start gap-3">
                {podeSelecionar && (
                    <Checkbox
                        aria-label={`Selecionar lembrete de ${lembrete.cliente?.nome ?? "cliente"}`}
                        isSelected={!!selecionado}
                        isDisabled={ocupado}
                        onChange={(marcado) => onSelecionar?.(lembrete, marcado)}
                        className="mt-0.5 shrink-0"
                    />
                )}

                <div className="flex min-w-0 flex-1 flex-col gap-1">
                    <span className="text-md font-semibold text-primary">{lembrete.motivo ?? lembrete.tipoRotulo}</span>
                    {mostrarCliente && lembrete.cliente && (
                        <span className="truncate text-sm text-secondary">
                            {lembrete.cliente.nome}
                            {lembrete.cliente.telefone || lembrete.cliente.telefoneMascarado
                                ? ` · ${lembrete.cliente.telefone ?? lembrete.cliente.telefoneMascarado}`
                                : ""}
                        </span>
                    )}
                    <span className={cx("text-xs", tom)}>{lembrete.vencimentoRotulo}</span>
                </div>

                <div className="flex shrink-0 flex-col items-end gap-1.5">
                    <Badge type="pill-color" color={REMINDER_STATUS_COLORS[lembrete.status]} size="sm">
                        {lembrete.statusRotulo}
                    </Badge>
                    <Badge type="color" color="gray" size="sm">
                        {REMINDER_TYPE_CHIPS[lembrete.tipo] ?? lembrete.tipoRotulo}
                    </Badge>
                </div>
            </div>

            <dl className="flex flex-wrap items-center gap-x-4 gap-y-1.5 text-xs text-tertiary">
                {mostrarCliente && lembrete.veiculo && (
                    <div className="flex items-center gap-2">
                        <dt className="sr-only">Veículo</dt>
                        <dd className="flex items-center gap-2">
                            <PlateBadge plate={lembrete.veiculo.placa} format={lembrete.veiculo.formatoPlaca} size="sm" />
                            <span className="truncate">
                                {lembrete.veiculo.marca} {lembrete.veiculo.familia || lembrete.veiculo.modelo}
                            </span>
                        </dd>
                    </div>
                )}

                <div className="flex items-center gap-1.5">
                    <dt className="sr-only">Canal</dt>
                    <MessageChatCircle className="size-3.5 shrink-0 text-quaternary" aria-hidden />
                    <dd>{lembrete.canalRotulo}</dd>
                </div>

                {lembrete.osNumero != null && lembrete.osNumero > 0 && (
                    <div className="flex items-center gap-1.5">
                        <dt className="sr-only">Ordem de serviço</dt>
                        <dd className="tabular-nums">OS #{lembrete.osNumero}</dd>
                    </div>
                )}

                {lembrete.responsavel && (
                    <div className="flex items-center gap-1.5">
                        <dt className="sr-only">Responsável</dt>
                        <dd className="truncate">{lembrete.responsavel.nome}</dd>
                    </div>
                )}
            </dl>

            {/* O que aconteceu com a mensagem: agendada, suprimida ou enviada. */}
            {lembrete.motivoSupressao ? (
                <p className="flex items-start gap-2 rounded-lg bg-warning-secondary p-2.5 text-xs text-warning-primary">
                    <AlertTriangle className="mt-0.5 size-4 shrink-0" aria-hidden />
                    <span>
                        A mensagem não foi enviada: {lembrete.motivoSupressaoRotulo ?? lembrete.motivoSupressao}. Vale um telefonema.
                    </span>
                </p>
            ) : lembrete.agendadaPara ? (
                <p className="flex items-center gap-2 text-xs text-success-primary">
                    <Clock className="size-3.5 shrink-0" aria-hidden />
                    <span>Mensagem na fila para sair às {horaDeLembrete(lembrete.agendadaPara)}</span>
                </p>
            ) : null}

            {naFila && (onEnviar || onAdiar || onConcluir || onCancelar) && (
                <Can permission="lembretes.editar">
                    <div className="flex flex-wrap items-center gap-2">
                        {onEnviar && lembrete.podeEnviar && (
                            <Button
                                size="sm"
                                color="primary"
                                iconLeading={Send01}
                                className="min-h-11"
                                isDisabled={ocupado}
                                onClick={() => onEnviar(lembrete)}
                            >
                                Enviar agora
                            </Button>
                        )}
                        {onAdiar && (
                            <Button
                                size="sm"
                                color="secondary"
                                iconLeading={Calendar}
                                className="min-h-11"
                                isDisabled={ocupado}
                                onClick={() => onAdiar(lembrete)}
                            >
                                Adiar
                            </Button>
                        )}
                        {onConcluir && (
                            <Button
                                size="sm"
                                color="tertiary"
                                iconLeading={CheckCircle}
                                className="min-h-11"
                                isDisabled={ocupado}
                                onClick={() => onConcluir(lembrete)}
                            >
                                Concluir
                            </Button>
                        )}
                        {onCancelar && (
                            <Button
                                size="sm"
                                color="link-destructive"
                                iconLeading={XClose}
                                className="min-h-11"
                                isDisabled={ocupado}
                                onClick={() => onCancelar(lembrete)}
                            >
                                Cancelar
                            </Button>
                        )}
                    </div>
                </Can>
            )}
        </div>
    );
}
