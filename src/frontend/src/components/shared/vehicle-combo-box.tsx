// Cascata FIPE: categoria → marca → modelo → ano, com a PRÉVIA do modelo e a BANDEIRA da marca
// aparecendo DURANTE a escolha — é o coração do pedido do dono do projeto (VEI-02).
//
// Contrato PLANO §3.23: `{ category, value: {brandCode, modelCode, yearCode}, onChange(FipeVehicle|null) }`.
// Decisões desta tela:
// • a marca já mostra a bandeira na lista, então dá para reconhecer a marca de olho;
// • escolhida a marca, a prévia aparece com a família do modelo mais provável — e troca a cada passo;
// • modelo é UM campo com busca dentro (antes eram dois: "Procurar modelo" + "Modelo"), e o filtro
//   é LOCAL sobre a lista inteira da marca — a cada tecla, sem rede (ver `filtrarModelos`);
// • FIPE fora do ar não trava nada: o aviso aparece e quem usa segue com marca/modelo digitados.
import { type KeyboardEvent as ReactKeyboardEvent, useEffect, useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Check, ChevronDown, SearchLg } from "@untitledui/icons";
import {
    Button as AriaButton,
    ComboBox as AriaComboBox,
    Group as AriaGroup,
    Input as AriaInput,
    Label as AriaLabel,
    ListBox as AriaListBox,
    ListBoxItem as AriaListBoxItem,
    Popover as AriaPopover,
} from "react-aria-components";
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
        // Lista INTEIRA da marca, sem o termo: o filtro é local (ver `filtrarModelos`). Mandar a busca
        // ao backend fazia uma requisição por tecla — no 4G da oficina a lista piscava e às vezes
        // chegava fora de ordem, e era o que obrigava a existir um segundo campo para escolher.
        queryKey: veiculosKeys.modelos(tenantId, category, value.brandCode, ""),
        queryFn: () => veiculosApi.modelos(category, value.brandCode!),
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

    const marcaEscolhida = useMemo(() => marcas.data?.find((m) => m.id === value.brandCode) ?? null, [marcas.data, value.brandCode]);
    const modeloEscolhido = useMemo(() => modelos.data?.find((m) => m.id === value.modelCode) ?? null, [modelos.data, value.modelCode]);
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
                        <div role="radiogroup" aria-label="Marca" className="grid max-h-56 grid-cols-2 gap-2 overflow-y-auto sm:grid-cols-3 lg:grid-cols-4">
                            {marcasFiltradas.map((marca) => (
                                <button
                                    key={marca.id}
                                    type="button"
                                    role="radio"
                                    aria-checked={value.brandCode === marca.id}
                                    onClick={() => escolherMarca(marca.id)}
                                    className={cx(
                                        "flex min-h-11 cursor-pointer items-center gap-2 rounded-lg px-2.5 py-2 text-left text-sm font-medium ring-1 outline-focus-ring transition ring-inset focus-visible:outline-2",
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

            {/* Modelo: UM campo, com busca dentro. Antes eram dois ("Procurar modelo" + "Modelo"),
                um para digitar e outro para escolher — o que obrigava a pessoa a entender que o
                primeiro alimentava o segundo. A lista da marca vem inteira e o filtro é no cliente
                (ver `filtrarModelos`), então o resultado aparece a cada tecla, sem rede. */}
            {value.brandCode && (
                <ModelComboBox
                    modelos={modelos.data ?? []}
                    carregando={modelos.isLoading}
                    busca={buscaModelo}
                    onBuscaChange={setBuscaModelo}
                    value={value.modelCode}
                    onChange={(modelCode) => onValueChange({ ...value, modelCode, yearCode: null })}
                />
            )}

            {/* Ano: a FIPE separa por ano + combustível, mas o combustível dela é um CÓDIGO e carro
                flex sai como "2013 Gasolina" — ao lado de um modelo que se chama "1.8/1.8 Flex 16V".
                O nome do modelo manda no rótulo (ver `rotuloDoAno`); o `id` não muda. */}
            {value.brandCode && value.modelCode && (
                <Select
                    label="Ano"
                    placeholder={anos.isLoading ? "Carregando…" : "Escolha o ano"}
                    isDisabled={anos.isLoading || !anos.data?.length}
                    options={(anos.data ?? []).map((a) => ({ id: a.id, label: rotuloDoAno(a.label, modeloEscolhido?.label) }))}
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
 * UM campo para o modelo, com a busca dentro — no molde do `SupplierComboBox`.
 *
 * Era um `Input` ("Procurar modelo") mais um `Select` ("Modelo"), e isso obrigava a recepção a
 * entender que o primeiro campo alimentava o segundo. Dois campos para uma escolha é um a mais.
 *
 * A lista chega inteira do backend (41 modelos na Honda; algumas centenas nas maiores) e o filtro é
 * local, então a lista responde a cada tecla, sem rede — antes cada letra era uma requisição, que no
 * 4G da oficina fazia a lista piscar e às vezes chegar fora de ordem.
 */
function ModelComboBox({
    modelos,
    carregando,
    busca,
    onBuscaChange,
    value,
    onChange,
}: {
    modelos: ItemFipe[];
    carregando: boolean;
    busca: string;
    onBuscaChange: (v: string) => void;
    value: string | null;
    onChange: (modelCode: string | null) => void;
}) {
    const escolhido = modelos.find((m) => m.id === value) ?? null;
    const visiveis = useMemo(() => filtrarModelos(modelos, busca), [modelos, busca]);

    return (
        <AriaComboBox
            items={visiveis}
            selectedKey={value}
            onSelectionChange={(key) => onChange(key === null ? null : String(key))}
            inputValue={busca || (escolhido?.label ?? "")}
            onInputChange={onBuscaChange}
            allowsEmptyCollection
            menuTrigger="focus"
            isDisabled={carregando && modelos.length === 0}
            className="flex w-full flex-col gap-1.5"
        >
            <AriaLabel className="text-sm font-medium text-secondary">Modelo</AriaLabel>

            <AriaGroup
                className={({ isFocusWithin }) =>
                    cx(
                        "flex h-11 items-center gap-2 rounded-lg bg-primary px-3 shadow-xs ring-1 ring-primary transition ring-inset",
                        isFocusWithin && "ring-2 ring-brand",
                    )
                }
            >
                <SearchLg className="size-4 shrink-0 text-fg-quaternary" aria-hidden="true" />
                <AriaInput
                    placeholder={carregando ? "Carregando modelos…" : "Digite parte do nome: civic sedan, gol 1.0…"}
                    className="min-w-0 flex-1 bg-transparent text-md text-primary outline-hidden placeholder:text-placeholder"
                />
                {(value || busca) && (
                    <button
                        type="button"
                        onClick={() => {
                            onBuscaChange("");
                            onChange(null);
                        }}
                        className="shrink-0 rounded px-1 text-xs font-semibold text-tertiary outline-focus-ring hover:text-secondary focus-visible:outline-2"
                    >
                        Limpar
                    </button>
                )}
                <AriaButton
                    aria-label="Abrir lista de modelos"
                    className="flex size-6 shrink-0 cursor-pointer items-center justify-center rounded text-fg-quaternary outline-focus-ring focus-visible:outline-2"
                >
                    <ChevronDown className="size-4" />
                </AriaButton>
            </AriaGroup>

            <AriaPopover
                offset={6}
                className="w-(--trigger-width) overflow-auto rounded-lg bg-primary shadow-lg ring-1 ring-secondary_alt outline-hidden ring-inset"
            >
                <AriaListBox className="max-h-60 overflow-y-auto p-1 outline-hidden">
                    {visiveis.length === 0 ? (
                        <div className="px-2.5 py-3 text-sm text-tertiary">
                            {carregando ? "Carregando modelos…" : "Nenhum modelo com esse texto. Apague para ver todos."}
                        </div>
                    ) : (
                        visiveis.map((m) => (
                            <AriaListBoxItem
                                key={m.id}
                                id={m.id}
                                textValue={m.label}
                                className="flex cursor-pointer items-center gap-2 rounded-md px-2.5 py-2 text-md text-primary outline-hidden data-[focused]:bg-primary_hover"
                            >
                                <span className="min-w-0 flex-1">
                                    <span className="block truncate">{m.label}</span>
                                    {m.familia && m.familia !== m.label && <span className="block truncate text-xs text-tertiary">{m.familia}</span>}
                                </span>
                                {m.id === value && <Check className="size-4 shrink-0 text-fg-brand-primary" />}
                            </AriaListBoxItem>
                        ))
                    )}
                </AriaListBox>
            </AriaPopover>
        </AriaComboBox>
    );
}
/**
 * ── BUSCA DE MARCA E MODELO ────────────────────────────────────────────────────────────────────
 *
 * O jeito ingênuo (`label.includes(busca)`) falha em tudo que a recepção digita de verdade:
 *
 * · "civic sedan lxs" não acha "Civic Sedan LXS 1.8/1.8 Flex 16V Aut. 4p" se a ordem das palavras
 *   mudar ("sedan civic"), e muda, porque ninguém decora o nome da FIPE;
 * · "16" não acha "16V" se a pessoa digitar "1.6" (e vice-versa);
 * · "gol 1.0" não acha "Gol 1.0 MI Total Flex 8V 4p" porque o ponto some de um lado só;
 * · "citroen" não acha "Citroën".
 *
 * Então: tira acento, baixa a caixa e COMPRIME (joga fora tudo que não é letra ou número) os dois
 * lados; depois cada palavra digitada tem de aparecer em qualquer posição. Ordem livre, pontuação
 * irrelevante, acento irrelevante.
 *
 * E ordena por relevância, porque achar 12 resultados e deixar o certo em nono é quase não achar:
 * começa com o que foi digitado > a palavra inteira bate > quanto antes aparece > nome mais curto
 * ("Gol" antes de "Gol Cross 1.6", quando se digita "gol").
 */

/** Sem acento e sem caixa: quem digita "citroen" tem de achar "Citroën". */
function semAcento(texto: string) {
    return texto.normalize("NFD").replace(/[̀-ͯ]/g, "").toLowerCase().trim();
}

/** Só letras e números: "1.8/1.8 Flex 16V" → "1818flex16v". É o que faz "1.6" achar "16V". */
function comprimir(texto: string) {
    return semAcento(texto).replace(/[^a-z0-9]/g, "");
}

/** Palavras digitadas, já comprimidas e sem as vazias. */
function palavras(busca: string): string[] {
    return semAcento(busca)
        .split(/\s+/)
        .map(comprimir)
        .filter((p) => p.length > 0);
}

/** Pontuação virando espaço: "1.8/1.8 Flex" → " 1 8 1 8 flex ", para achar palavra inteira. */
function emPalavras(texto: string) {
    return ` ${semAcento(texto)
        .replace(/[^a-z0-9]+/g, " ")
        .trim()} `;
}

interface Pontuado<T> {
    item: T;
    peso: number;
    tamanho: number;
}

/**
 * Filtra e ORDENA por relevância. Serve a marca e ao modelo: a diferença entre eles é só o tamanho
 * da lista, não a regra. Busca vazia devolve a lista como veio.
 */
export function filtrarItensFipe<T extends { label: string; familia?: string | null }>(itens: T[], busca: string): T[] {
    const termos = palavras(busca);
    if (termos.length === 0) return itens;

    const pontuados: Pontuado<T>[] = [];

    for (const item of itens) {
        const comprimido = comprimir(item.label);
        const comEspacos = emPalavras(item.label);
        const familia = item.familia ? comprimir(item.familia) : "";

        // TODAS as palavras digitadas têm de aparecer — é o "e" que faz "civic sedan" ser mais
        // específico que "civic", em vez de trazer tudo que tem qualquer uma das duas.
        if (!termos.every((t) => comprimido.includes(t) || familia.includes(t))) continue;

        const primeiro = termos[0];
        let peso = 0;
        if (comprimido.startsWith(primeiro)) peso += 100;
        if (comEspacos.includes(` ${primeiro} `)) peso += 40;
        if (familia && familia.startsWith(primeiro)) peso += 20;
        // Quanto mais cedo a primeira palavra aparece, mais provável ser o que a pessoa quis.
        peso -= Math.min(comprimido.indexOf(primeiro), 30);

        pontuados.push({ item, peso, tamanho: item.label.length });
    }

    // Empate no peso: nome mais curto primeiro ("Gol" antes de "Gol Cross 1.6").
    pontuados.sort((a, b) => b.peso - a.peso || a.tamanho - b.tamanho);
    return pontuados.map((p) => p.item);
}

/** Marcas: a FIPE devolve ~90 por categoria e a lista inteira já veio numa requisição. */
export function filtrarMarcas(marcas: ItemFipe[], busca: string): ItemFipe[] {
    return filtrarItensFipe(marcas, busca);
}

/**
 * Modelos: a lista da marca vem INTEIRA (41 na Honda, algumas centenas nas maiores) e o filtro é
 * aqui. Antes cada tecla ia ao backend, o que no 4G da oficina fazia a lista piscar e às vezes
 * chegar fora de ordem — e era por isso que havia DOIS campos ("Procurar modelo" + "Modelo"), um
 * para digitar e outro para escolher.
 */
export function filtrarModelos(modelos: ItemFipe[], busca: string): ItemFipe[] {
    return filtrarItensFipe(modelos, busca);
}

/**
 * O combustível que a FIPE devolve na lista de anos é um CÓDIGO (1 = gasolina), e carro flex sai
 * como "2008 Gasolina" — enquanto o nome do modelo diz "1.8/1.8 Flex 16V". O dono da oficina vê os
 * dois na mesma tela e conclui, com razão, que o sistema errou.
 *
 * O nome do modelo é texto da PRÓPRIA FIPE e é mais específico que o código, então ele manda no
 * rótulo. O `id` do ano não muda (é ele que a consulta de preço usa) — só o que a pessoa lê.
 */
export function rotuloDoAno(rotuloFipe: string, nomeDoModelo: string | null | undefined): string {
    const ano = rotuloFipe.trim().split(/\s+/)[0] ?? rotuloFipe;
    const modelo = semAcento(nomeDoModelo ?? "");

    const combustivel = modelo.includes("flex")
        ? "Flex"
        : modelo.includes("eletric") || modelo.includes("eletrico")
          ? "Elétrico"
          : modelo.includes("hibrid")
            ? "Híbrido"
            : modelo.includes("diesel")
              ? "Diesel"
              : modelo.includes("alcool") || modelo.includes("etanol")
                ? "Álcool"
                : null;

    // Sem pista no nome do modelo, o rótulo da FIPE segue como veio.
    return combustivel ? `${ano} ${combustivel}` : rotuloFipe;
}
