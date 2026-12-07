// Cascata FIPE: categoria → marca → modelo → ano, com a PRÉVIA do modelo e a BANDEIRA da marca
// aparecendo DURANTE a escolha — é o coração do pedido do dono do projeto (VEI-02).
//
// Contrato PLANO §3.23: `{ category, value: {brandCode, modelCode, yearCode}, onChange(FipeVehicle|null) }`.
// Decisões desta tela:
// • a marca já mostra a bandeira na lista, então dá para reconhecer a marca de olho;
// • escolhida a marca, a prévia aparece com a família do modelo mais provável — e troca a cada passo;
// • o filtro de modelos é feito no BACKEND (a FIPE devolve centenas por marca e isso travaria o celular);
// • FIPE fora do ar não trava nada: o aviso aparece e quem usa segue com marca/modelo digitados.
import { type KeyboardEvent as ReactKeyboardEvent, useEffect, useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { SearchLg } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Input } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { BrandLogo } from "@/components/shared/brand-logo";
import { ChipGroup } from "@/components/shared/chip-group";
import { VehiclePreview } from "@/components/shared/vehicle-preview";
import type { VehicleCategory } from "@/lib/api/types";
import { type FipeVeiculo, type ItemFipe, veiculosApi, veiculosKeys } from "@/lib/api/veiculos";
import { useAuth } from "@/lib/auth";
import { VEHICLE_CATEGORY_LABELS, VEHICLE_CATEGORY_ORDER } from "@/lib/labels/veiculos";
import { cx } from "@/utils/cx";

export interface VehicleComboBoxValue {
    brandCode: string | null;
    modelCode: string | null;
    yearCode: string | null;
}

export interface VehicleComboBoxProps {
    category: VehicleCategory;
    onCategoryChange?: (category: VehicleCategory) => void;
    value: VehicleComboBoxValue;
    onValueChange: (value: VehicleComboBoxValue) => void;
    /** Veículo FIPE completo quando os três códigos estão escolhidos; `null` enquanto falta algo. */
    onChange: (vehicle: FipeVeiculo | null) => void;
    /** Esconde os chips de categoria (quando o passo anterior do wizard já escolheu). */
    hideCategory?: boolean;
    /** Mostra a prévia grande acima da cascata (padrão: sim). */
    showPreview?: boolean;
    className?: string;
}

export function VehicleComboBox({
    category,
    onCategoryChange,
    value,
    onValueChange,
    onChange,
    hideCategory,
    showPreview = true,
    className,
}: VehicleComboBoxProps) {
    const { tenant } = useAuth();
    const tenantId = tenant?.id ?? null;
    const [buscaModelo, setBuscaModelo] = useState("");
    const [buscaMarca, setBuscaMarca] = useState("");

    const marcas = useQuery({
        queryKey: veiculosKeys.marcas(tenantId, category),
        queryFn: () => veiculosApi.marcas(category),
        // A tabela FIPE muda uma vez por mês: cache longo, e o backend ainda guarda 24 h.
        staleTime: 60 * 60_000,
    });

    const modelos = useQuery({
        queryKey: veiculosKeys.modelos(tenantId, category, value.brandCode, buscaModelo),
        queryFn: () => veiculosApi.modelos(category, value.brandCode!, buscaModelo || undefined),
        enabled: !!value.brandCode,
        staleTime: 60 * 60_000,
    });

    const anos = useQuery({
        queryKey: veiculosKeys.anos(tenantId, category, value.brandCode, value.modelCode),
        queryFn: () => veiculosApi.anos(category, value.brandCode!, value.modelCode!),
        enabled: !!value.brandCode && !!value.modelCode,
        staleTime: 60 * 60_000,
    });

    const veiculo = useQuery({
        queryKey: veiculosKeys.veiculoFipe(tenantId, category, value.brandCode, value.modelCode, value.yearCode),
        queryFn: () => veiculosApi.veiculoFipe(category, value.brandCode!, value.modelCode!, value.yearCode!),
        enabled: !!value.brandCode && !!value.modelCode && !!value.yearCode,
        staleTime: 60 * 60_000,
    });

    // Avisa o pai só quando o veículo completo chega (ou quando a escolha é desfeita).
    useEffect(() => {
        if (value.brandCode && value.modelCode && value.yearCode) {
            if (veiculo.data) onChange(veiculo.data);
        } else {
            onChange(null);
        }
        // `onChange` fora das dependências de propósito: muitas telas passam função nova a cada render.
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [veiculo.data, value.brandCode, value.modelCode, value.yearCode]);

    const marcaEscolhida = useMemo(
        () => marcas.data?.find((m) => m.id === value.brandCode) ?? null,
        [marcas.data, value.brandCode],
    );
    const modeloEscolhido = useMemo(
        () => modelos.data?.find((m) => m.id === value.modelCode) ?? null,
        [modelos.data, value.modelCode],
    );
    const anoEscolhido = useMemo(() => anos.data?.find((a) => a.id === value.yearCode) ?? null, [anos.data, value.yearCode]);

    // A FIPE devolve ~90 marcas por categoria. Rolar uma grade de 90 no celular é mais lento que
    // digitar "hon", então filtra aqui mesmo: a lista inteira já veio numa requisição (ao contrário
    // dos modelos, que são centenas por marca e ficam no backend).
    const marcasFiltradas = useMemo(() => filtrarMarcas(marcas.data ?? [], buscaMarca), [marcas.data, buscaMarca]);

    // Prévia acompanha o passo: marca → marca+família → marca+família+ano.
    const familiaDaPrevia = veiculo.data?.modelFamily ?? modeloEscolhido?.familia ?? null;
    const anoDaPrevia = veiculo.data?.modelYear ?? (anoEscolhido ? Number.parseInt(anoEscolhido.label, 10) || null : null);
    const marcaDaPrevia = veiculo.data?.brandName ?? marcaEscolhida?.label ?? null;

    function escolherMarca(brandCode: string) {
        setBuscaModelo("");
        onValueChange({ brandCode, modelCode: null, yearCode: null });
    }

    /** Enter com um único resultado escolhe a marca — e não deixa o Enter avançar o passo do wizard. */
    function teclaNaBuscaDeMarca(e: ReactKeyboardEvent<HTMLDivElement>) {
        if (e.key !== "Enter" || marcasFiltradas.length !== 1) return;
        e.preventDefault();
        e.stopPropagation();
        escolherMarca(marcasFiltradas[0].id);
    }

    const fipeIndisponivel = marcas.isError || (marcas.isSuccess && marcas.data.length === 0);

    return (
        <div className={cx("flex flex-col gap-4", className)}>
            {showPreview && (
                <VehiclePreview
                    brand={marcaDaPrevia}
                    modelFamily={familiaDaPrevia}
                    year={anoDaPrevia}
                    category={category}
                    size="lg"
                    logoUrl={marcaEscolhida?.logoUrl ?? undefined}
                    caption={
                        veiculo.data
                            ? [veiculo.data.brandName, veiculo.data.modelFamily, veiculo.data.modelYear].filter(Boolean).join(" ")
                            : marcaDaPrevia
                              ? "Escolha o modelo para ver a foto certa"
                              : "Escolha a marca para começar"
                    }
                />
            )}

            {!hideCategory && (
                <div className="flex flex-col gap-1.5">
                    <span className="text-sm font-medium text-secondary">Tipo de veículo</span>
                    <ChipGroup
                        aria-label="Tipo de veículo"
                        allowEmpty={false}
                        options={VEHICLE_CATEGORY_ORDER.map((id) => ({ id, label: VEHICLE_CATEGORY_LABELS[id] }))}
                        value={category}
                        onChange={(id) => {
                            if (!id || id === category) return;
                            // Trocar a categoria troca a tabela FIPE (cars ↔ motorcycles): a escolha reinicia.
                            onCategoryChange?.(id as VehicleCategory);
                            onValueChange({ brandCode: null, modelCode: null, yearCode: null });
                            setBuscaMarca("");
                            setBuscaModelo("");
                        }}
                    />
                </div>
            )}

            {fipeIndisponivel && (
                <p className="rounded-lg bg-warning-primary px-3 py-2 text-sm text-warning-primary">
                    A tabela FIPE não respondeu agora. Você pode digitar marca e modelo à mão e salvar normalmente.
                </p>
            )}

            {/* Marca: grade de cartões com a bandeira, porque reconhecer o logo é mais rápido que ler. */}
            <div className="flex flex-col gap-1.5">
                <span className="text-sm font-medium text-secondary">Marca</span>
                {marcas.isLoading ? (
                    <GradeDeEsqueletos />
                ) : (
                    <>
                        {(marcas.data?.length ?? 0) > 12 && (
                            <div onKeyDown={teclaNaBuscaDeMarca}>
                                <Input
                                    aria-label="Procurar marca"
                                    placeholder="Procurar marca (ex.: honda, vw)"
                                    value={buscaMarca}
                                    onChange={(v: string) => setBuscaMarca(v)}
                                    icon={SearchLg}
                                    size="md"
                                />
                            </div>
                        )}
                        <div
                            role="radiogroup"
                            aria-label="Marca"
                            className="grid max-h-56 grid-cols-2 gap-2 overflow-y-auto sm:grid-cols-3 lg:grid-cols-4"
                        >
                            {marcasFiltradas.map((marca) => (
                                <button
                                    key={marca.id}
                                    type="button"
                                    role="radio"
                                    aria-checked={value.brandCode === marca.id}
                                    onClick={() => escolherMarca(marca.id)}
                                    className={cx(
                                        "flex min-h-11 cursor-pointer items-center gap-2 rounded-lg px-2.5 py-2 text-left text-sm font-medium outline-focus-ring ring-1 ring-inset transition focus-visible:outline-2",
                                        value.brandCode === marca.id
                                            ? "bg-brand-primary text-brand-secondary ring-brand"
                                            : "bg-primary text-secondary ring-secondary hover:bg-primary_hover",
                                    )}
                                >
                                    <BrandLogo brand={marca.label} src={marca.logoUrl} size="sm" />
                                    <span className="truncate">{marca.label}</span>
                                </button>
                            ))}
                        </div>
                        {marcas.data && marcas.data.length > 0 && (
                            <p className="text-xs text-quaternary">
                                {marcasFiltradas.length === marcas.data.length
                                    ? `${marcas.data.length} marcas na tabela FIPE`
                                    : marcasFiltradas.length === 0
                                      ? "Nenhuma marca com esse texto. Limpe a busca ou digite marca e modelo à mão."
                                      : `${marcasFiltradas.length} de ${marcas.data.length} marcas`}
                            </p>
                        )}
                    </>
                )}
            </div>

            {/* Modelo: busca no backend (sem acento) + Select. A FIPE tem centenas por marca. */}
            {value.brandCode && (
                <div className="flex flex-col gap-2">
                    <Input
                        label="Procurar modelo"
                        placeholder="Ex.: civic, onix, strada"
                        value={buscaModelo}
                        onChange={(v: string) => setBuscaModelo(v)}
                        icon={SearchLg}
                        size="md"
                        hint={modelos.isLoading ? "Buscando modelos…" : undefined}
                    />
                    <Select
                        label="Modelo"
                        placeholder={modelos.isLoading ? "Carregando…" : "Escolha o modelo"}
                        isDisabled={modelos.isLoading || !modelos.data?.length}
                        options={(modelos.data ?? []).map((m) => ({ id: m.id, label: m.label, supportingText: m.familia ?? undefined }))}
                        value={value.modelCode}
                        onChange={(modelCode) => onValueChange({ ...value, modelCode, yearCode: null })}
                        hint={
                            modelos.isSuccess && modelos.data.length === 0
                                ? "Nenhum modelo com esse texto. Limpe a busca para ver todos."
                                : undefined
                        }
                    />
                </div>
            )}

            {/* Ano: a FIPE separa por ano + combustível ("2013 Gasolina"). */}
            {value.brandCode && value.modelCode && (
                <Select
                    label="Ano"
                    placeholder={anos.isLoading ? "Carregando…" : "Escolha o ano"}
                    isDisabled={anos.isLoading || !anos.data?.length}
                    options={(anos.data ?? []).map(paraItem)}
                    value={value.yearCode}
                    onChange={(yearCode) => onValueChange({ ...value, yearCode })}
                />
            )}

            {/* Resumo do que foi escolhido, com valor FIPE — some sozinho se a FIPE não respondeu. */}
            {veiculo.data && (
                <div className="flex flex-col gap-2 rounded-xl bg-secondary p-3">
                    <div className="flex items-start gap-3">
                        <BrandLogo brand={veiculo.data.brandName} src={veiculo.data.logoUrl} size="md" />
                        <div className="min-w-0 flex-1">
                            <p className="truncate text-sm font-semibold text-primary">{veiculo.data.modelName}</p>
                            <p className="text-xs text-tertiary">
                                {[veiculo.data.brandName, veiculo.data.modelFamily, veiculo.data.modelYear].filter(Boolean).join(" · ")}
                            </p>
                        </div>
                        {veiculo.data.price !== null && (
                            <Badge color="brand" size="sm" type="pill-color">
                                {veiculo.data.price.toLocaleString("pt-BR", { style: "currency", currency: "BRL" })}
                            </Badge>
                        )}
                    </div>
                    {veiculo.data.referenceMonth && (
                        <p className="text-xs text-quaternary">
                            FIPE {veiculo.data.codeFipe ?? ""} · referência {veiculo.data.referenceMonth}
                        </p>
                    )}
                </div>
            )}
        </div>
    );
}

const paraItem = (item: ItemFipe) => ({ id: item.id, label: item.label });

function GradeDeEsqueletos() {
    return (
        <div aria-busy="true" aria-label="Carregando marcas" className="grid grid-cols-2 gap-2 sm:grid-cols-3 lg:grid-cols-4">
            {Array.from({ length: 8 }, (_, i) => (
                <div key={i} className="h-11 animate-pulse rounded-lg bg-secondary motion-reduce:animate-none" />
            ))}
        </div>
    );
}

/**
 * Filtra as marcas pelo que foi digitado. A FIPE devolve ~90 marcas por categoria, e rolar uma grade
 * de 90 no celular é mais lento que digitar "hon" — então o filtro é no cliente, porque a lista
 * inteira já veio numa requisição (ao contrário dos modelos, que são centenas por marca).
 */
export function filtrarMarcas(marcas: ItemFipe[], busca: string): ItemFipe[] {
    const alvo = semAcento(busca);
    if (!alvo) return marcas;
    return marcas.filter((m) => semAcento(m.label).includes(alvo));
}

/** Sem acento e sem caixa: quem digita "citroen" tem de achar "Citroën". */
function semAcento(texto: string) {
    return texto
        .normalize("NFD")
        .replace(/[̀-ͯ]/g, "")
        .toLowerCase()
        .trim();
}
