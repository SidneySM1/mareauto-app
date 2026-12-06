// Criar/editar fornecedor (TELAS §3.18; CAT-06). Fornecedor é do catálogo e vive aqui mesmo com o
// Estoque desligado, porque o item terceirizado do orçamento aponta para ele.
import { type FormEvent, useEffect, useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Toggle } from "@/components/base/toggle/toggle";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { ApiError, errorMessage } from "@/lib/api";
import { type Fornecedor, type FornecedorInput, catalogoApi, catalogoKeys } from "@/lib/api/catalogo";
import { useAuth } from "@/lib/auth";
import { notify } from "@/lib/notify";
import { formatDocument, maskDocument } from "@/utils/document";
import { maskPhone } from "@/utils/phone";

export interface FornecedorSheetProps {
    open: boolean;
    onClose: () => void;
    fornecedor?: Fornecedor | null;
    /** Nome pré-preenchido quando vem do "Cadastrar …" do seletor. */
    nomeInicial?: string;
}

interface Form {
    nome: string;
    documento: string;
    telefone: string;
    email: string;
    contato: string;
    prazo: string;
    observacoes: string;
    ativo: boolean;
}

const VAZIO: Form = { nome: "", documento: "", telefone: "", email: "", contato: "", prazo: "", observacoes: "", ativo: true };

export function FornecedorSheet({ open, onClose, fornecedor, nomeInicial }: FornecedorSheetProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();
    const [form, setForm] = useState<Form>(VAZIO);
    const [erros, setErros] = useState<Record<string, string>>({});

    useEffect(() => {
        if (!open) return;
        setForm(
            fornecedor
                ? {
                      nome: fornecedor.nome,
                      documento: fornecedor.documento ? formatDocument(fornecedor.documento) : "",
                      telefone: fornecedor.telefoneFormatado ?? "",
                      email: fornecedor.email ?? "",
                      contato: fornecedor.contato ?? "",
                      prazo: fornecedor.prazoEntregaDias === null ? "" : String(fornecedor.prazoEntregaDias),
                      observacoes: fornecedor.observacoes ?? "",
                      ativo: fornecedor.ativo,
                  }
                : { ...VAZIO, nome: nomeInicial ?? "" },
        );
        setErros({});
    }, [open, fornecedor, nomeInicial]);

    const set = <K extends keyof Form>(campo: K, valor: Form[K]) => setForm((f) => ({ ...f, [campo]: valor }));

    const salvar = useMutation({
        mutationFn: (body: FornecedorInput) =>
            fornecedor ? catalogoApi.fornecedores.atualizar(fornecedor.id, body) : catalogoApi.fornecedores.criar(body),
        onSuccess: (salvo) => {
            queryClient.invalidateQueries({ queryKey: catalogoKeys.todos(tenant?.id) });
            notify.success(fornecedor ? "Fornecedor atualizado" : "Fornecedor criado", salvo.nome);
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
            nome: form.nome,
            documento: form.documento || null,
            telefone: form.telefone || null,
            email: form.email || null,
            contato: form.contato || null,
            prazoEntregaDias: form.prazo.trim() === "" ? null : Number(form.prazo),
            observacoes: form.observacoes || null,
            ativo: form.ativo,
        });
    };

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            isDismissable={!salvar.isPending}
            title={fornecedor ? "Editar fornecedor" : "Novo fornecedor"}
            description="Usado nas peças, no item terceirizado do orçamento e nas compras."
            desktopWidthClassName="sm:max-w-[520px]"
            footer={
                <div className="flex flex-col gap-2 sm:flex-row sm:justify-end">
                    <Button color="secondary" size="lg" onClick={onClose} isDisabled={salvar.isPending} className="min-h-11 sm:min-w-32">
                        Cancelar
                    </Button>
                    <Button type="submit" form="form-fornecedor" size="lg" isLoading={salvar.isPending} showTextWhileLoading className="min-h-11 sm:min-w-32">
                        Salvar
                    </Button>
                </div>
            }
        >
            <form id="form-fornecedor" onSubmit={enviar} noValidate className="flex flex-col gap-4 pb-2">
                <Input
                    label="Nome"
                    value={form.nome}
                    onChange={(v) => set("nome", v)}
                    placeholder="Auto Peças Maré"
                    isRequired
                    autoFocus
                    isInvalid={!!erros.nome}
                    hint={erros.nome}
                />

                <div className="grid gap-4 sm:grid-cols-2">
                    <Input
                        label="CPF/CNPJ"
                        value={form.documento}
                        onChange={(v) => set("documento", maskDocument(v))}
                        inputMode="numeric"
                        placeholder="00.000.000/0000-00"
                        isInvalid={!!erros.documento}
                        hint={erros.documento ?? "Opcional."}
                    />
                    <Input
                        label="Telefone (WhatsApp)"
                        value={form.telefone}
                        onChange={(v) => set("telefone", maskPhone(v))}
                        inputMode="tel"
                        placeholder="(85) 99999-0000"
                        isInvalid={!!erros.telefone}
                        hint={erros.telefone}
                    />
                </div>

                <div className="grid gap-4 sm:grid-cols-2">
                    <Input
                        label="Contato"
                        value={form.contato}
                        onChange={(v) => set("contato", v)}
                        placeholder="Quem atende"
                        isInvalid={!!erros.contato}
                        hint={erros.contato}
                    />
                    <Input
                        label="Prazo de entrega (dias)"
                        value={form.prazo}
                        onChange={(v) => set("prazo", v.replace(/\D/g, ""))}
                        inputMode="numeric"
                        placeholder="2"
                        isInvalid={!!erros.prazoEntregaDias}
                        hint={erros.prazoEntregaDias}
                    />
                </div>

                <Input
                    label="E-mail"
                    value={form.email}
                    onChange={(v) => set("email", v)}
                    type="email"
                    inputMode="email"
                    placeholder="vendas@fornecedor.com.br"
                    isInvalid={!!erros.email}
                    hint={erros.email}
                />

                <Input
                    label="Observações"
                    value={form.observacoes}
                    onChange={(v) => set("observacoes", v)}
                    placeholder="Condições de pagamento, entrega, o que costuma ter"
                />

                {fornecedor && fornecedor.pecasVinculadas > 0 && (
                    <p className="text-sm text-tertiary">
                        {fornecedor.pecasVinculadas} {fornecedor.pecasVinculadas === 1 ? "peça usa" : "peças usam"} este fornecedor como preferido.
                    </p>
                )}

                <Toggle
                    label="Fornecedor ativo"
                    hint="Desativado não aparece no seletor de fornecedor."
                    isSelected={form.ativo}
                    onChange={(v) => set("ativo", v)}
                    size="md"
                    switchFirst
                />
            </form>
        </BottomSheet>
    );
}
