// Criar/editar serviço de mão de obra (TELAS §3.18; CAT-01). Slideout/sheet com rodapé fixo no
// celular. Preço por hora mostra o valor-hora (em branco = o da oficina) e a prévia do total, para a
// pessoa ver o que o cliente vai ver.
import { type FormEvent, useEffect, useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Select } from "@/components/base/select/select";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Toggle } from "@/components/base/toggle/toggle";
import { SynonymsInput } from "@/components/features/catalogo/synonyms-input";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { MoneyInput } from "@/components/shared/money-input";
import { PercentInput } from "@/components/shared/percent-input";
import { ApiError, errorMessage } from "@/lib/api";
import { type Servico, type ServicoInput, catalogoApi, catalogoKeys } from "@/lib/api/catalogo";
import type { PriceType } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { PRICE_TYPE_HINTS, PRICE_TYPE_LABELS, horasParaMinutos, minutosParaHoras } from "@/lib/labels/catalogo";
import { notify } from "@/lib/notify";
import { formatMoney } from "@/utils/money";

export interface ServicoSheetProps {
    open: boolean;
    onClose: () => void;
    /** Sem `servico` o formulário cria. */
    servico?: Servico | null;
    categorias: string[];
    valorHoraPadrao: number;
}

interface Form {
    codigo: string;
    nome: string;
    sinonimos: string[];
    descricao: string;
    categoria: string;
    horas: string;
    tipoPreco: PriceType;
    preco: number | null;
    valorHora: number | null;
    garantiaDias: string;
    garantiaKm: string;
    comissao: number | null;
    ativo: boolean;
}

const VAZIO: Form = {
    codigo: "",
    nome: "",
    sinonimos: [],
    descricao: "",
    categoria: "Geral",
    horas: "0,5",
    tipoPreco: "Fixed",
    preco: null,
    valorHora: null,
    garantiaDias: "90",
    garantiaKm: "5000",
    comissao: null,
    ativo: true,
};

function doServico(servico: Servico): Form {
    return {
        codigo: servico.codigo,
        nome: servico.nome,
        sinonimos: servico.sinonimos,
        descricao: servico.descricao ?? "",
        categoria: servico.categoria,
        horas: String(minutosParaHoras(servico.minutosPadrao) ?? 0).replace(".", ","),
        tipoPreco: servico.tipoPreco,
        preco: servico.preco,
        valorHora: servico.valorHora,
        garantiaDias: servico.garantiaDias === null ? "" : String(servico.garantiaDias),
        garantiaKm: servico.garantiaKm === null ? "" : String(servico.garantiaKm),
        comissao: servico.comissaoPercent,
        ativo: servico.ativo,
    };
}

function numeroOuNulo(texto: string): number | null {
    const limpo = texto.replace(",", ".").trim();
    if (limpo === "") return null;
    const n = Number(limpo);
    return Number.isFinite(n) ? n : null;
}

export function ServicoSheet({ open, onClose, servico, categorias, valorHoraPadrao }: ServicoSheetProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();
    const [form, setForm] = useState<Form>(VAZIO);
    const [erros, setErros] = useState<Record<string, string>>({});

    useEffect(() => {
        if (!open) return;
        setForm(servico ? doServico(servico) : VAZIO);
        setErros({});
    }, [open, servico]);

    const set = <K extends keyof Form>(campo: K, valor: Form[K]) => setForm((f) => ({ ...f, [campo]: valor }));

    const minutos = horasParaMinutos(numeroOuNulo(form.horas) ?? 0);
    const horaEfetiva = form.valorHora ?? valorHoraPadrao;
    const previaPorHora = Math.round(((horaEfetiva * minutos) / 60) * 100) / 100;

    const salvar = useMutation({
        mutationFn: (body: ServicoInput) => (servico ? catalogoApi.servicos.atualizar(servico.id, body) : catalogoApi.servicos.criar(body)),
        onSuccess: (salvo) => {
            queryClient.invalidateQueries({ queryKey: catalogoKeys.todos(tenant?.id) });
            notify.success(servico ? "Serviço atualizado" : "Serviço criado", salvo.nome);
            onClose();
        },
        onError: (erro) => {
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
            codigo: form.codigo,
            nome: form.nome,
            sinonimos: form.sinonimos,
            descricao: form.descricao || null,
            categoria: form.categoria,
            minutosPadrao: minutos,
            tipoPreco: form.tipoPreco,
            preco: form.tipoPreco === "Fixed" ? form.preco : null,
            valorHora: form.tipoPreco === "Hourly" ? form.valorHora : null,
            garantiaDias: numeroOuNulo(form.garantiaDias),
            garantiaKm: numeroOuNulo(form.garantiaKm),
            maintenanceTypeId: servico?.maintenanceTypeId ?? null,
            comissaoPercent: form.comissao,
            ativo: form.ativo,
        });
    };

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            isDismissable={!salvar.isPending}
            title={servico ? "Editar serviço" : "Novo serviço"}
            description="Mão de obra que entra no orçamento."
            size="tall"
            desktopWidthClassName="sm:max-w-[560px]"
            footer={
                <div className="flex flex-col gap-2 sm:flex-row sm:justify-end">
                    <Button color="secondary" size="lg" onClick={onClose} isDisabled={salvar.isPending} className="min-h-11 sm:min-w-32">
                        Cancelar
                    </Button>
                    <Button type="submit" form="form-servico" size="lg" isLoading={salvar.isPending} showTextWhileLoading className="min-h-11 sm:min-w-32">
                        Salvar
                    </Button>
                </div>
            }
        >
            <form id="form-servico" onSubmit={enviar} noValidate className="flex flex-col gap-4 pb-2">
                <div className="grid gap-4 sm:grid-cols-2">
                    <Input
                        label="Código"
                        value={form.codigo}
                        onChange={(v) => set("codigo", v.toUpperCase())}
                        placeholder="OLEO-MOTOR"
                        isRequired
                        isInvalid={!!erros.codigo}
                        hint={erros.codigo}
                    />
                    <Select
                        label="Categoria"
                        value={form.categoria}
                        onChange={(v) => set("categoria", v)}
                        options={categorias.map((c) => ({ id: c, label: c }))}
                        isInvalid={!!erros.categoria}
                        hint={erros.categoria}
                    />
                </div>

                <Input
                    label="Nome"
                    value={form.nome}
                    onChange={(v) => set("nome", v)}
                    placeholder="Troca de óleo do motor"
                    isRequired
                    isInvalid={!!erros.nome}
                    hint={erros.nome}
                />

                <SynonymsInput
                    value={form.sinonimos}
                    onChange={(v) => set("sinonimos", v)}
                    hint="Ajudam a achar o serviço na busca do orçamento."
                />

                <div className="grid gap-4 sm:grid-cols-2">
                    <Input
                        label="Tempo padrão (horas)"
                        value={form.horas}
                        onChange={(v) => set("horas", v)}
                        placeholder="0,5"
                        inputMode="decimal"
                        isInvalid={!!erros.minutosPadrao}
                        hint={erros.minutosPadrao ?? `${minutos} min`}
                    />
                    <Select
                        label="Cobrança"
                        value={form.tipoPreco}
                        onChange={(v) => set("tipoPreco", v as PriceType)}
                        options={[
                            { id: "Fixed", label: PRICE_TYPE_LABELS.Fixed, supportingText: PRICE_TYPE_HINTS.Fixed },
                            { id: "Hourly", label: PRICE_TYPE_LABELS.Hourly, supportingText: PRICE_TYPE_HINTS.Hourly },
                        ]}
                    />
                </div>

                {form.tipoPreco === "Fixed" ? (
                    <MoneyInput
                        label="Preço"
                        value={form.preco}
                        onChange={(v) => set("preco", v)}
                        isRequired
                        isInvalid={!!erros.preco}
                        hint={erros.preco}
                    />
                ) : (
                    <MoneyInput
                        label="Valor-hora deste serviço"
                        value={form.valorHora}
                        onChange={(v) => set("valorHora", v)}
                        suffix="/ hora"
                        isInvalid={!!erros.valorHora}
                        hint={
                            erros.valorHora ??
                            `Em branco usa o valor-hora da oficina (${formatMoney(valorHoraPadrao)}). Fica ${formatMoney(previaPorHora)} neste tempo.`
                        }
                    />
                )}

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
                    <Input
                        label="Garantia (km)"
                        value={form.garantiaKm}
                        onChange={(v) => set("garantiaKm", v)}
                        inputMode="numeric"
                        placeholder="5000"
                        isInvalid={!!erros.garantiaKm}
                        hint={erros.garantiaKm}
                    />
                </div>

                <PercentInput
                    label="Comissão do mecânico"
                    value={form.comissao}
                    onChange={(v) => set("comissao", v)}
                    isInvalid={!!erros.comissaoPercent}
                    hint={erros.comissaoPercent ?? "Em branco usa o percentual do próprio mecânico."}
                />

                <Input
                    label="Descrição"
                    value={form.descricao}
                    onChange={(v) => set("descricao", v)}
                    placeholder="O que está incluído"
                    isInvalid={!!erros.descricao}
                    hint={erros.descricao}
                />

                <Toggle
                    label="Serviço ativo"
                    hint="Desativado não aparece na busca do orçamento."
                    isSelected={form.ativo}
                    onChange={(v) => set("ativo", v)}
                    size="md"
                    switchFirst
                />
            </form>
        </BottomSheet>
    );
}
