// Criar/editar peça (TELAS §3.18; CAT-02). Custo e markup só aparecem para quem tem
// `catalogo.ver_custo_peca`; saldo, mínimo, localização e fornecedor preferido só com o módulo
// Estoque ligado. Markup e preço de venda andam juntos: mexer num recalcula o outro.
import { type FormEvent, useEffect, useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { Toggle } from "@/components/base/toggle/toggle";
import { SynonymsInput } from "@/components/features/catalogo/synonyms-input";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { MoneyInput } from "@/components/shared/money-input";
import { PercentInput } from "@/components/shared/percent-input";
import { SupplierComboBox } from "@/components/shared/supplier-combo-box";
import { ApiError, errorMessage } from "@/lib/api";
import { type Peca, type PecaInput, catalogoApi, catalogoKeys } from "@/lib/api/catalogo";
import { useAuth } from "@/lib/auth";
import { unidadeLabel } from "@/lib/labels/catalogo";
import { notify } from "@/lib/notify";
import { formatMoney, roundMoney } from "@/utils/money";

export interface PecaSheetProps {
    open: boolean;
    onClose: () => void;
    peca?: Peca | null;
    unidades: string[];
    podeVerCusto: boolean;
    estoqueLigado: boolean;
}

interface Form {
    sku: string;
    nome: string;
    sinonimos: string[];
    fabricante: string;
    codigoFabricante: string;
    codigoBarras: string;
    unidade: string;
    custo: number | null;
    markup: number | null;
    precoVenda: number | null;
    aplicacao: string;
    garantiaDias: string;
    estoqueMinimo: string;
    localizacao: string;
    fornecedorId: string | null;
    ativo: boolean;
}

const VAZIO: Form = {
    sku: "",
    nome: "",
    sinonimos: [],
    fabricante: "",
    codigoFabricante: "",
    codigoBarras: "",
    unidade: "UN",
    custo: null,
    markup: null,
    precoVenda: null,
    aplicacao: "",
    garantiaDias: "90",
    estoqueMinimo: "",
    localizacao: "",
    fornecedorId: null,
    ativo: true,
};

function daPeca(peca: Peca): Form {
    return {
        sku: peca.sku,
        nome: peca.nome,
        sinonimos: peca.sinonimos,
        fabricante: peca.fabricante ?? "",
        codigoFabricante: peca.codigoFabricante ?? "",
        codigoBarras: peca.codigoBarras ?? "",
        unidade: peca.unidade,
        custo: peca.custo,
        markup: peca.markupPercent,
        precoVenda: peca.precoVenda,
        aplicacao: peca.aplicacao ?? "",
        garantiaDias: peca.garantiaDias === null ? "" : String(peca.garantiaDias),
        estoqueMinimo: peca.estoqueMinimo === null ? "" : String(peca.estoqueMinimo),
        localizacao: peca.localizacao ?? "",
        fornecedorId: peca.fornecedorId,
        ativo: peca.ativo,
    };
}

function numeroOuNulo(texto: string): number | null {
    const limpo = texto.replace(",", ".").trim();
    if (limpo === "") return null;
    const n = Number(limpo);
    return Number.isFinite(n) ? n : null;
}

export function PecaSheet({ open, onClose, peca, unidades, podeVerCusto, estoqueLigado }: PecaSheetProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();
    const [form, setForm] = useState<Form>(VAZIO);
    const [erros, setErros] = useState<Record<string, string>>({});
    // Qual campo a pessoa mexeu por último decide quem manda na conta (markup ou preço).
    const [markupManda, setMarkupManda] = useState(false);

    useEffect(() => {
        if (!open) return;
        setForm(peca ? daPeca(peca) : VAZIO);
        setErros({});
        setMarkupManda(false);
    }, [open, peca]);

    const set = <K extends keyof Form>(campo: K, valor: Form[K]) => setForm((f) => ({ ...f, [campo]: valor }));

    /** Mexeu no custo ou no markup: recalcula o preço de venda na hora (a pessoa vê o resultado). */
    const mexeuNaConta = (custo: number | null, markup: number | null) => {
        setMarkupManda(true);
        setForm((f) => ({
            ...f,
            custo,
            markup,
            precoVenda: custo !== null && custo > 0 && markup !== null ? roundMoney(custo * (1 + markup / 100)) : f.precoVenda,
        }));
    };

    /** Mexeu no preço: o markup passa a ser o deduzido. */
    const mexeuNoPreco = (precoVenda: number | null) => {
        setMarkupManda(false);
        setForm((f) => ({
            ...f,
            precoVenda,
            markup: f.custo !== null && f.custo > 0 && precoVenda !== null ? roundMoney((precoVenda / f.custo - 1) * 100) : f.markup,
        }));
    };

    const salvar = useMutation({
        mutationFn: (body: PecaInput) => (peca ? catalogoApi.pecas.atualizar(peca.id, body) : catalogoApi.pecas.criar(body)),
        onSuccess: (salvo) => {
            queryClient.invalidateQueries({ queryKey: catalogoKeys.todos(tenant?.id) });
            notify.success(peca ? "Peça atualizada" : "Peça criada", salvo.nome);
            onClose();
        },
        onError: (erro) => {
            if (erro instanceof ApiError && erro.code === "conflito_edicao") {
                notify.warning("Alguém editou esta peça antes", "Feche, abra de novo e refaça a alteração.");
                return;
            }
            if (erro instanceof ApiError && erro.fields) {
                setErros(erro.fields);
                notify.warning("Confira os campos destacados", erro.message);
                return;
            }
            notify.warning("Não deu para salvar", errorMessage(erro));
        },
    });

    const enviar = (e: FormEvent) => {
        e.preventDefault();
        setErros({});
        salvar.mutate({
            sku: form.sku,
            nome: form.nome,
            sinonimos: form.sinonimos,
            fabricante: form.fabricante || null,
            codigoFabricante: form.codigoFabricante || null,
            codigoBarras: form.codigoBarras || null,
            unidade: form.unidade,
            custo: podeVerCusto ? form.custo : (peca?.custo ?? null),
            precoVenda: form.precoVenda,
            markupPercent: markupManda ? form.markup : null,
            aplicacao: form.aplicacao || null,
            garantiaDias: numeroOuNulo(form.garantiaDias),
            estoqueMinimo: estoqueLigado ? numeroOuNulo(form.estoqueMinimo) : null,
            localizacao: estoqueLigado ? form.localizacao || null : null,
            fornecedorId: form.fornecedorId,
            ativo: form.ativo,
            rowVersion: peca?.rowVersion ?? null,
        });
    };

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            isDismissable={!salvar.isPending}
            title={peca ? "Editar peça" : "Nova peça"}
            description="Peça que entra no orçamento e no pedido de compra."
            size="tall"
            desktopWidthClassName="sm:max-w-[560px]"
            footer={
                <div className="flex flex-col gap-2 sm:flex-row sm:justify-end">
                    <Button color="secondary" size="lg" onClick={onClose} isDisabled={salvar.isPending} className="min-h-11 sm:min-w-32">
                        Cancelar
                    </Button>
                    <Button type="submit" form="form-peca" size="lg" isLoading={salvar.isPending} showTextWhileLoading className="min-h-11 sm:min-w-32">
                        Salvar
                    </Button>
                </div>
            }
        >
            <form id="form-peca" onSubmit={enviar} noValidate className="flex flex-col gap-4 pb-2">
                <div className="grid gap-4 sm:grid-cols-2">
                    <Input
                        label="Código (SKU)"
                        value={form.sku}
                        onChange={(v) => set("sku", v.toUpperCase())}
                        placeholder="FO-1234"
                        isRequired
                        isInvalid={!!erros.sku}
                        hint={erros.sku}
                    />
                    <Select
                        label="Unidade"
                        value={form.unidade}
                        onChange={(v) => set("unidade", v)}
                        options={unidades.map((u) => ({ id: u, label: `${u} — ${unidadeLabel(u)}` }))}
                        isInvalid={!!erros.unidade}
                        hint={erros.unidade}
                    />
                </div>

                <Input
                    label="Nome"
                    value={form.nome}
                    onChange={(v) => set("nome", v)}
                    placeholder="Filtro de óleo"
                    isRequired
                    isInvalid={!!erros.nome}
                    hint={erros.nome}
                />

                <SynonymsInput value={form.sinonimos} onChange={(v) => set("sinonimos", v)} hint="Como a oficina chama a peça." />

                <div className="grid gap-4 sm:grid-cols-2">
                    <Input label="Fabricante" value={form.fabricante} onChange={(v) => set("fabricante", v)} placeholder="Tecfil" />
                    <Input
                        label="Código do fabricante"
                        value={form.codigoFabricante}
                        onChange={(v) => set("codigoFabricante", v)}
                        placeholder="PSL-560"
                    />
                </div>

                {podeVerCusto && (
                    <div className="grid gap-4 sm:grid-cols-2">
                        <MoneyInput
                            label="Custo"
                            value={form.custo}
                            onChange={(v) => mexeuNaConta(v, form.markup)}
                            isInvalid={!!erros.custo}
                            hint={erros.custo}
                        />
                        <PercentInput
                            label="Markup"
                            value={form.markup}
                            onChange={(v) => mexeuNaConta(form.custo, v)}
                            allowNegative
                            isInvalid={!!erros.markupPercent}
                            hint={erros.markupPercent ?? "Sobre o custo."}
                        />
                    </div>
                )}

                <MoneyInput
                    label="Preço de venda"
                    value={form.precoVenda}
                    onChange={mexeuNoPreco}
                    isRequired
                    isInvalid={!!erros.precoVenda}
                    hint={
                        erros.precoVenda ??
                        (podeVerCusto && form.custo && form.precoVenda
                            ? `Margem de ${formatMoney(form.precoVenda - form.custo)} por ${form.unidade}.`
                            : undefined)
                    }
                />

                <Input
                    label="Aplicação"
                    value={form.aplicacao}
                    onChange={(v) => set("aplicacao", v)}
                    placeholder="Gol G5/G6 1.0 2009–2016"
                    hint="Entra na busca: dá para achar a peça pelo carro."
                />

                <div className="grid gap-4 sm:grid-cols-2">
                    <Input
                        label="Garantia (dias)"
                        value={form.garantiaDias}
                        onChange={(v) => set("garantiaDias", v)}
                        inputMode="numeric"
                        placeholder="90"
                        isInvalid={!!erros.garantiaDias}
                        hint={erros.garantiaDias}
                    />
                    <Input label="Código de barras" value={form.codigoBarras} onChange={(v) => set("codigoBarras", v)} inputMode="numeric" />
                </div>

                {estoqueLigado && (
                    <div className="grid gap-4 sm:grid-cols-2">
                        <Input
                            label="Estoque mínimo"
                            value={form.estoqueMinimo}
                            onChange={(v) => set("estoqueMinimo", v)}
                            inputMode="decimal"
                            isInvalid={!!erros.estoqueMinimo}
                            hint={erros.estoqueMinimo ?? "Avisa quando o saldo chega aqui."}
                        />
                        <Input label="Localização" value={form.localizacao} onChange={(v) => set("localizacao", v)} placeholder="Prateleira B3" />
                    </div>
                )}

                <SupplierComboBox
                    label="Fornecedor preferido"
                    value={form.fornecedorId}
                    onChange={(id) => set("fornecedorId", id)}
                    isInvalid={!!erros.fornecedorId}
                    hint={erros.fornecedorId}
                />

                {peca && estoqueLigado && (
                    <p className="text-sm text-tertiary">
                        Saldo atual: <span className="font-medium text-secondary">{peca.saldoDisponivel ?? 0}</span> {peca.unidade}
                        {peca.reservado ? ` · ${peca.reservado} reservado` : ""} — quem movimenta é o Estoque.
                    </p>
                )}

                <Toggle
                    label="Peça ativa"
                    hint="Desativada não aparece na busca do orçamento."
                    isSelected={form.ativo}
                    onChange={(v) => set("ativo", v)}
                    size="md"
                    switchFirst
                />
            </form>
        </BottomSheet>
    );
}
