// Seletor de fornecedor (TELAS §4; CAT-06). Fornecedor é do CATÁLOGO e está sempre disponível, mesmo
// com o módulo Estoque desligado — por isso este componente serve tanto à peça (fornecedor preferido)
// quanto ao item terceirizado do orçamento e ao pedido de compra.
import { type ReactNode, useMemo, useState } from "react";
import { Check, ChevronDown, SearchLg } from "@untitledui/icons";
import { useQuery } from "@tanstack/react-query";
import {
    Button as AriaButton,
    ComboBox as AriaComboBox,
    Input as AriaInput,
    Group as AriaGroup,
    Label as AriaLabel,
    ListBox as AriaListBox,
    ListBoxItem as AriaListBoxItem,
    Popover as AriaPopover,
} from "react-aria-components";
import { HintText } from "@/components/base/input/hint-text";
import { catalogoApi, catalogoKeys } from "@/lib/api/catalogo";
import { useAuth } from "@/lib/auth";
import { cx } from "@/utils/cx";

export interface SupplierComboBoxProps {
    /** Id do fornecedor escolhido; `null` = nenhum. */
    value: string | null;
    onChange: (id: string | null) => void;
    label?: string;
    placeholder?: string;
    hint?: ReactNode;
    isInvalid?: boolean;
    isRequired?: boolean;
    isDisabled?: boolean;
    hideLabel?: boolean;
    /** Só fornecedores ativos (padrão true). */
    onlyActive?: boolean;
    /** Ação "Cadastrar fornecedor" no fim da lista (a tela abre o formulário). */
    onCreate?: (nome: string) => void;
    className?: string;
}

export function SupplierComboBox({
    value,
    onChange,
    label = "Fornecedor",
    placeholder = "Buscar fornecedor",
    hint,
    isInvalid,
    isRequired,
    isDisabled,
    hideLabel,
    onlyActive = true,
    onCreate,
    className,
}: SupplierComboBoxProps) {
    const { tenant } = useAuth();
    const [filtro, setFiltro] = useState("");

    // A lista de fornecedores é curta e muda pouco: busca a página inteira uma vez e filtra na tela.
    const params = useMemo(() => ({ pageSize: 100, ativo: onlyActive ? true : undefined }), [onlyActive]);
    const { data, isLoading } = useQuery({
        queryKey: catalogoKeys.fornecedores(tenant?.id, params),
        queryFn: () => catalogoApi.fornecedores.listar(params),
        enabled: !!tenant?.id,
        staleTime: 5 * 60_000,
    });

    const fornecedores = data?.items ?? [];
    const termo = filtro.trim().toLowerCase();
    const visiveis = termo
        ? fornecedores.filter((f) => `${f.nome} ${f.contato ?? ""} ${f.documento ?? ""}`.toLowerCase().includes(termo))
        : fornecedores;

    const escolhido = fornecedores.find((f) => f.id === value) ?? null;

    return (
        <AriaComboBox
            items={visiveis}
            selectedKey={value}
            onSelectionChange={(key) => onChange(key === null ? null : String(key))}
            inputValue={filtro || (escolhido?.nome ?? "")}
            onInputChange={setFiltro}
            allowsEmptyCollection
            menuTrigger="focus"
            isRequired={isRequired}
            isDisabled={isDisabled}
            isInvalid={isInvalid}
            className={cx("flex w-full flex-col gap-1.5", className)}
        >
            {hideLabel ? (
                <AriaLabel className="sr-only">{label}</AriaLabel>
            ) : (
                <AriaLabel className="text-sm font-medium text-secondary">
                    {label}
                    {isRequired && <span className="text-brand-tertiary"> *</span>}
                </AriaLabel>
            )}

            <AriaGroup
                className={({ isFocusWithin }) =>
                    cx(
                        "flex h-11 items-center gap-2 rounded-lg bg-primary px-3 shadow-xs ring-1 ring-primary transition ring-inset",
                        isFocusWithin && "ring-2 ring-brand",
                        isInvalid && "ring-error_subtle",
                        isDisabled && "cursor-not-allowed bg-disabled_subtle",
                    )
                }
            >
                <SearchLg className="size-4 shrink-0 text-fg-quaternary" aria-hidden="true" />
                <AriaInput
                    placeholder={placeholder}
                    className="min-w-0 flex-1 bg-transparent text-md text-primary outline-hidden placeholder:text-placeholder disabled:cursor-not-allowed disabled:text-disabled"
                />
                {value && !isDisabled && (
                    <button
                        type="button"
                        onClick={() => {
                            setFiltro("");
                            onChange(null);
                        }}
                        className="shrink-0 rounded px-1 text-xs font-semibold text-tertiary outline-focus-ring hover:text-secondary focus-visible:outline-2"
                    >
                        Limpar
                    </button>
                )}
                <AriaButton
                    aria-label="Abrir lista de fornecedores"
                    className="flex size-6 shrink-0 cursor-pointer items-center justify-center rounded text-fg-quaternary outline-focus-ring focus-visible:outline-2"
                >
                    <ChevronDown className="size-4" />
                </AriaButton>
            </AriaGroup>

            {hint && <HintText isInvalid={isInvalid}>{hint}</HintText>}

            <AriaPopover
                offset={6}
                className="w-(--trigger-width) overflow-auto rounded-lg bg-primary shadow-lg ring-1 ring-secondary_alt outline-hidden ring-inset"
            >
                <AriaListBox className="max-h-60 overflow-y-auto p-1 outline-hidden">
                    {visiveis.length === 0 ? (
                        <div className="px-2.5 py-3 text-sm text-tertiary">
                            {isLoading ? "Carregando fornecedores…" : "Nenhum fornecedor com este nome."}
                            {!isLoading && onCreate && (
                                <button
                                    type="button"
                                    onClick={() => onCreate(filtro.trim())}
                                    className="mt-2 block min-h-11 w-full rounded-md px-2 text-left text-sm font-semibold text-brand-secondary hover:bg-primary_hover"
                                >
                                    Cadastrar “{filtro.trim() || "novo fornecedor"}”
                                </button>
                            )}
                        </div>
                    ) : (
                        visiveis.map((fornecedor) => (
                            <AriaListBoxItem
                                key={fornecedor.id}
                                id={fornecedor.id}
                                textValue={fornecedor.nome}
                                className="flex min-h-11 cursor-pointer items-center gap-2 rounded-md px-2.5 py-2 text-md text-primary outline-hidden data-[focused]:bg-primary_hover"
                            >
                                {({ isSelected }) => (
                                    <>
                                        <span className="min-w-0 flex-1 truncate">
                                            {fornecedor.nome}
                                            {fornecedor.contato && <span className="text-tertiary"> · {fornecedor.contato}</span>}
                                        </span>
                                        {fornecedor.prazoEntregaDias !== null && (
                                            <span className="shrink-0 text-xs text-tertiary">{fornecedor.prazoEntregaDias} d</span>
                                        )}
                                        {isSelected && <Check className="size-4 shrink-0 text-fg-brand-primary" />}
                                    </>
                                )}
                            </AriaListBoxItem>
                        ))
                    )}
                </AriaListBox>
            </AriaPopover>
        </AriaComboBox>
    );
}
