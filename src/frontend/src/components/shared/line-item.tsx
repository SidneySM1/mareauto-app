// Uma linha do orçamento, editável (TELAS §3.7; PLANO §3.23). Dois formatos no mesmo componente:
// `variant="row"` para a tabela do desktop e `variant="card"` para o mobile (cards com
// QuantityStepper e MoneyInput, alvos ≥ 44 px).
//
// O componente é CONTROLADO: cada mudança sobe por `onChange` com o campo alterado, e quem decide
// quando salvar é a tela (que faz o autosave de 600 ms de ORC-02). Assim o mesmo componente serve ao
// editor interno e à leitura (`readOnly`), sem duas implementações da mesma linha.
import { type ReactNode } from "react";
import { AlertTriangle, Image01, Trash01 } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { ButtonUtility } from "@/components/base/buttons/button-utility";
import { MoneyInput } from "@/components/shared/money-input";
import { QuantityStepper } from "@/components/shared/quantity-stepper";
import type { ItemDoOrcamento } from "@/lib/api/orcamento";
import type { Urgency } from "@/lib/api/types";
import { URGENCIES } from "@/lib/api/types";
import { urgencyLabel } from "@/lib/labels/base";
import {
    APPROVAL_STATUS_COLORS,
    ITEM_EXECUCAO_COLORS,
    URGENCY_COLORS,
} from "@/lib/labels/orcamento";
import { cx } from "@/utils/cx";
import { formatMoney } from "@/utils/money";

/** Campos que a linha pode alterar; a tela traduz para o `PUT …/itens/{id}`. */
export interface LineItemChange {
    quantidade?: number;
    precoUnitario?: number | null;
    desconto?: number | null;
    urgencia?: Urgency;
    explicacao?: string;
}

export interface LineItemProps {
    item: ItemDoOrcamento;
    variant?: "row" | "card";
    readOnly?: boolean;
    /** Esconde a coluna de execução (antes de o cliente aprovar ela não diz nada). */
    showExecution?: boolean;
    onChange?: (change: LineItemChange) => void;
    onRemove?: () => void;
    onPhotos?: () => void;
    /** Ação extra no fim da linha (ex.: "Retornou do terceiro"). */
    extra?: ReactNode;
    /** Marca a linha como alterada e ainda não salva. */
    isDirty?: boolean;
    className?: string;
}

const URGENCIAS: { id: Urgency; label: string }[] = URGENCIES.map((u) => ({ id: u, label: urgencyLabel(u) }));

export function LineItem({
    item,
    variant = "row",
    readOnly,
    showExecution,
    onChange,
    onRemove,
    onPhotos,
    extra,
    isDirty,
    className,
}: LineItemProps) {
    const travado = readOnly || item.aprovacao === "Approved";
    const desconto = item.tipo === "Discount";

    const selo = (
        <div className="flex flex-wrap items-center gap-1.5">
            {!desconto && (
                <Badge size="sm" color={URGENCY_COLORS[item.urgencia]}>
                    {item.urgenciaRotulo}
                </Badge>
            )}
            <Badge size="sm" color={APPROVAL_STATUS_COLORS[item.aprovacao]}>
                {item.aprovacaoRotulo}
            </Badge>
            {showExecution && item.execucao !== "NotStarted" && (
                <Badge size="sm" color={ITEM_EXECUCAO_COLORS[item.execucao]}>
                    {item.motivoBloqueioRotulo ?? item.execucaoRotulo}
                </Badge>
            )}
            {item.origem === "Ai" && (
                <Badge size="sm" color="indigo">
                    IA
                </Badge>
            )}
            {item.cobertoPorGarantia && (
                <Badge size="sm" color="blue">
                    Garantia
                </Badge>
            )}
        </div>
    );

    const acoes = (
        <div className="flex items-center gap-1">
            {onPhotos && (
                <ButtonUtility
                    size="xs"
                    color="tertiary"
                    icon={Image01}
                    tooltip={item.fotos > 0 ? `${item.fotos} foto(s)` : "Vincular foto"}
                    onClick={onPhotos}
                />
            )}
            {item.fotos > 0 && <span className="text-xs text-tertiary tabular-nums">{item.fotos}</span>}
            {onRemove && !travado && (
                <ButtonUtility size="xs" color="tertiary" icon={Trash01} tooltip="Remover item" onClick={onRemove} />
            )}
            {extra}
        </div>
    );

    // ── mobile: card ──
    if (variant === "card") {
        return (
            <li
                className={cx(
                    "flex flex-col gap-3 rounded-xl bg-primary p-3 ring-1 ring-secondary ring-inset",
                    isDirty && "ring-brand",
                    className,
                )}
            >
                <div className="flex items-start justify-between gap-2">
                    <div className="flex min-w-0 flex-col gap-1">
                        <span className="text-sm font-medium text-primary">{item.descricao}</span>
                        <span className="text-xs text-tertiary">{item.tipoRotulo}</span>
                    </div>
                    {acoes}
                </div>

                {selo}

                {!travado && (
                    <div className="grid grid-cols-2 gap-3">
                        <QuantityStepper
                            label="Qtd."
                            value={item.quantidade}
                            onChange={(quantidade) => onChange?.({ quantidade })}
                            decimals={3}
                            size="sm"
                        />
                        <MoneyInput
                            label="Unitário"
                            size="sm"
                            value={item.precoUnitario}
                            onChange={(precoUnitario) => onChange?.({ precoUnitario })}
                        />
                    </div>
                )}

                {!travado && (
                    <div className="flex flex-col gap-1.5">
                        <span className="text-xs font-medium text-secondary">Urgência</span>
                        <div className="flex gap-1.5">
                            {URGENCIAS.map((u) => (
                                <button
                                    key={u.id}
                                    type="button"
                                    aria-pressed={item.urgencia === u.id}
                                    onClick={() => onChange?.({ urgencia: u.id })}
                                    className={cx(
                                        "min-h-11 flex-1 rounded-lg px-2 text-xs font-medium ring-1 ring-secondary ring-inset",
                                        item.urgencia === u.id
                                            ? "bg-brand-primary text-brand-secondary ring-brand"
                                            : "bg-primary text-tertiary",
                                    )}
                                >
                                    {u.label}
                                </button>
                            ))}
                        </div>
                    </div>
                )}

                <textarea
                    rows={2}
                    readOnly={travado}
                    defaultValue={item.explicacao ?? ""}
                    onBlur={(e) => !travado && onChange?.({ explicacao: e.target.value })}
                    placeholder="Explicação para o cliente (ex.: pastilha com 2 mm)"
                    aria-label="Explicação visível ao cliente"
                    className="w-full resize-none rounded-lg bg-primary px-3 py-2 text-sm text-primary ring-1 ring-secondary outline-hidden ring-inset placeholder:text-placeholder focus:ring-2 focus:ring-brand read-only:text-tertiary"
                />

                <div className="flex items-center justify-between border-t border-secondary pt-2">
                    <span className="text-xs text-tertiary">
                        {item.quantidade.toLocaleString("pt-BR", { maximumFractionDigits: 3 })} × {formatMoney(item.precoUnitario)}
                    </span>
                    <span className="text-md font-semibold text-primary tabular-nums">{formatMoney(item.total)}</span>
                </div>
            </li>
        );
    }

    // ── desktop: linha de tabela ──
    return (
        <tr className={cx("border-b border-secondary last:border-b-0", isDirty && "bg-brand-primary", className)}>
            <td className="px-4 py-3 align-top">
                <div className="flex flex-col gap-1">
                    <span className="text-sm font-medium text-primary">{item.descricao}</span>
                    <div className="flex items-center gap-2">
                        <span className="text-xs text-tertiary">{item.tipoRotulo}</span>
                        {item.fornecedorNome && <span className="text-xs text-tertiary">· {item.fornecedorNome}</span>}
                        {item.minutos ? <span className="text-xs text-tertiary">· {item.minutos} min</span> : null}
                    </div>
                    <input
                        type="text"
                        readOnly={travado}
                        defaultValue={item.explicacao ?? ""}
                        onBlur={(e) => !travado && onChange?.({ explicacao: e.target.value })}
                        placeholder="Explicação para o cliente"
                        aria-label="Explicação visível ao cliente"
                        className="w-full max-w-md rounded-md bg-primary px-2 py-1 text-xs text-secondary ring-1 ring-secondary outline-hidden ring-inset placeholder:text-placeholder focus:ring-2 focus:ring-brand read-only:ring-transparent"
                    />
                </div>
            </td>
            <td className="w-32 px-2 py-3 align-top">
                {travado ? (
                    <span className="text-sm text-secondary tabular-nums">
                        {item.quantidade.toLocaleString("pt-BR", { maximumFractionDigits: 3 })}
                    </span>
                ) : (
                    <QuantityStepper
                        value={item.quantidade}
                        onChange={(quantidade) => onChange?.({ quantidade })}
                        decimals={3}
                        size="sm"
                        aria-label={`Quantidade de ${item.descricao}`}
                    />
                )}
            </td>
            <td className="w-36 px-2 py-3 align-top">
                {travado ? (
                    <span className="text-sm text-secondary tabular-nums">{formatMoney(item.precoUnitario)}</span>
                ) : (
                    <MoneyInput
                        size="sm"
                        hideLabel
                        aria-label={`Preço unitário de ${item.descricao}`}
                        value={item.precoUnitario}
                        onChange={(precoUnitario) => onChange?.({ precoUnitario })}
                    />
                )}
            </td>
            <td className="w-32 px-2 py-3 align-top">
                {travado ? (
                    <span className="text-sm text-secondary tabular-nums">
                        {item.desconto > 0 ? `− ${formatMoney(item.desconto)}` : "—"}
                    </span>
                ) : (
                    <MoneyInput
                        size="sm"
                        hideLabel
                        aria-label={`Desconto de ${item.descricao}`}
                        value={item.desconto || null}
                        onChange={(valor) => onChange?.({ desconto: valor })}
                    />
                )}
            </td>
            <td className="w-32 px-2 py-3 text-right align-top">
                <span className="text-sm font-semibold text-primary tabular-nums">{formatMoney(item.total)}</span>
            </td>
            <td className="w-44 px-2 py-3 align-top">
                <div className="flex flex-col gap-1.5">
                    {selo}
                    {!travado && (
                        <div className="flex gap-1">
                            {URGENCIAS.map((u) => (
                                <button
                                    key={u.id}
                                    type="button"
                                    aria-pressed={item.urgencia === u.id}
                                    title={u.label}
                                    onClick={() => onChange?.({ urgencia: u.id })}
                                    className={cx(
                                        "rounded px-1.5 py-0.5 text-[10px] font-semibold uppercase ring-1 ring-secondary ring-inset",
                                        item.urgencia === u.id
                                            ? "bg-brand-primary text-brand-secondary ring-brand"
                                            : "bg-primary text-quaternary",
                                    )}
                                >
                                    {u.label.slice(0, 3)}
                                </button>
                            ))}
                        </div>
                    )}
                    {item.aprovacao === "Rejected" && item.urgencia === "Safety" && (
                        <span className="flex items-center gap-1 text-xs text-error-primary">
                            <AlertTriangle className="size-3" />
                            {item.segurancaConfirmada ? "Recusa confirmada" : "Recusa sem confirmação"}
                        </span>
                    )}
                </div>
            </td>
            <td className="w-28 px-2 py-3 align-top">{acoes}</td>
        </tr>
    );
}
