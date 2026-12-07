// Uma garantia em formato de card. É o mesmo componente no celular (dentro do MobileList de
// `/garantias`) e na aba Garantias da OS, para a informação não mudar de lugar entre as duas telas.
//
// A hierarquia é a da pergunta do balcão: o ITEM garantido primeiro (é o que o cliente diz), depois a
// validade, depois placa/OS. A situação vai num selo, e o vencimento próximo em amarelo.
import { ArrowUpRight, ShieldTick } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { PlateBadge } from "@/components/shared/plate-badge";
import { Can } from "@/components/shared/role-gate";
import type { GarantiaItem } from "@/lib/api/garantia";
import { kmDeGarantia, tomDoVencimento, WARRANTY_STATUS_COLORS } from "@/lib/labels/garantia";
import { cx } from "@/utils/cx";

export interface GarantiaCardProps {
    garantia: GarantiaItem;
    /** Mostra a placa e o veículo (na aba da OS o cabeçalho já diz qual carro é). */
    mostrarVeiculo?: boolean;
    /** "Abrir retorno em garantia" (RN-28); ausente esconde o botão. */
    onAcionar?: (garantia: GarantiaItem) => void;
    /** "Anular" (Dono/Gerente). */
    onAnular?: (garantia: GarantiaItem) => void;
    /** Abre a OS de origem. */
    onAbrirOs?: (garantia: GarantiaItem) => void;
    className?: string;
}

const TOM_DO_VENCIMENTO = {
    default: "text-tertiary",
    warning: "font-medium text-warning-primary",
    muted: "text-quaternary",
} as const;

export function GarantiaCard({ garantia, mostrarVeiculo = true, onAcionar, onAnular, onAbrirOs, className }: GarantiaCardProps) {
    const veiculo = garantia.veiculo;
    const tom = TOM_DO_VENCIMENTO[tomDoVencimento(garantia.diasParaVencer)];

    return (
        <div className={cx("flex min-w-0 flex-col gap-3 rounded-xl bg-primary p-4 ring-1 ring-secondary ring-inset", className)}>
            <div className="flex min-w-0 items-start justify-between gap-3">
                <div className="flex min-w-0 flex-col gap-1">
                    <span className="truncate text-md font-semibold text-primary">{garantia.descricao}</span>
                    <span className="text-sm text-secondary">{garantia.validadeRotulo}</span>
                    <span className={cx("text-xs", tom)}>{garantia.vencimentoRotulo}</span>
                </div>
                <div className="flex shrink-0 flex-col items-end gap-1.5">
                    <Badge type="pill-color" color={WARRANTY_STATUS_COLORS[garantia.status]} size="sm">
                        {garantia.statusRotulo}
                    </Badge>
                    {garantia.retornoEmAberto && (
                        <Badge type="color" color="warning" size="sm">
                            Retorno aberto
                        </Badge>
                    )}
                </div>
            </div>

            <dl className="flex flex-wrap items-center gap-x-4 gap-y-1.5 text-xs text-tertiary">
                {mostrarVeiculo && veiculo && (
                    <div className="flex items-center gap-2">
                        <dt className="sr-only">Veículo</dt>
                        <dd className="flex items-center gap-2">
                            <PlateBadge plate={veiculo.placa} format={veiculo.formatoPlaca} size="sm" />
                            <span className="truncate">
                                {veiculo.marca} {veiculo.familia || veiculo.modelo}
                                {veiculo.anoModelo ? ` ${veiculo.anoModelo}` : ""}
                            </span>
                        </dd>
                    </div>
                )}
                {garantia.osNumero > 0 && (
                    <div>
                        <dt className="sr-only">OS de origem</dt>
                        <dd className="tabular-nums">OS #{garantia.osNumero}</dd>
                    </div>
                )}
                <div>
                    <dt className="sr-only">Km na entrega</dt>
                    <dd className="tabular-nums">entrou com {kmDeGarantia(garantia.inicioKm)}</dd>
                </div>
                {garantia.mecanico && (
                    <div>
                        <dt className="sr-only">Mecânico</dt>
                        <dd className="truncate">{garantia.mecanico.nome}</dd>
                    </div>
                )}
            </dl>

            {garantia.motivoAnulacao && (
                <p className="rounded-lg bg-secondary p-2.5 text-xs text-secondary">
                    <span className="font-medium">Anulada:</span> {garantia.motivoAnulacao}
                </p>
            )}
            {garantia.termos && <p className="text-xs text-tertiary italic">{garantia.termos}</p>}

            {(onAcionar || onAnular || onAbrirOs) && (
                <div className="flex flex-wrap gap-2">
                    {onAcionar && garantia.podeAcionar && (
                        <Can permission="garantia.acionar">
                            <Button size="sm" color="secondary" className="min-h-11" iconLeading={ShieldTick} onClick={() => onAcionar(garantia)}>
                                Abrir retorno
                            </Button>
                        </Can>
                    )}
                    {onAbrirOs && garantia.osNumero > 0 && (
                        <Button size="sm" color="link-gray" className="min-h-11" iconTrailing={ArrowUpRight} onClick={() => onAbrirOs(garantia)}>
                            Ver OS #{garantia.osNumero}
                        </Button>
                    )}
                    {onAnular && garantia.status === "Active" && (
                        <Can permission="garantia.editar">
                            <Button size="sm" color="link-destructive" className="ml-auto min-h-11" onClick={() => onAnular(garantia)}>
                                Anular
                            </Button>
                        </Can>
                    )}
                </div>
            )}
        </div>
    );
}
