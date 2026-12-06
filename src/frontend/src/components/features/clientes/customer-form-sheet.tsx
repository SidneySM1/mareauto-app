// Formulário de cliente em folha inferior (mobile) / modal (desktop) — serve para criar ("+ Cliente"
// de TELAS §3.13) e para editar a ficha. O mínimo é nome + telefone (RN-01); o resto fica numa seção
// "Mais dados" recolhida, para o balcão não precisar rolar nada no caso comum.
//
// CEP e CNPJ preenchem sozinhos (ViaCEP / BrasilAPI). Falha de provedor é silenciosa: o campo
// continua editável à mão e o cadastro nunca trava por causa disso.
import { type FormEvent, useEffect, useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { ChevronDown } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { Toggle } from "@/components/base/toggle/toggle";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { PhoneInput } from "@/components/shared/phone-input";
import { ApiError, errorMessage } from "@/lib/api";
import { type ClienteDetalhe, type ClientePayload, clientesApi } from "@/lib/api/clientes";
import type { CustomerType, PreferredChannel } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { CUSTOMER_SOURCE_ITEMS, CUSTOMER_TYPE_ITEMS, PREFERRED_CHANNEL_ITEMS } from "@/lib/labels/clientes";
import { notify } from "@/lib/notify";
import { maskDocument, onlyDigits } from "@/utils/document";

export interface CustomerFormSheetProps {
    open: boolean;
    onClose: () => void;
    /** Com cliente = edição; sem = novo. */
    cliente?: ClienteDetalhe | null;
    /** Chamado depois de salvar (criação devolve o id novo). */
    onSaved?: (id: string) => void;
}

interface FormState {
    tipo: CustomerType;
    nome: string;
    nomeFantasia: string;
    telefone: string | null;
    telefone2: string | null;
    temWhatsApp: boolean;
    documento: string;
    email: string;
    nascimento: string;
    cep: string;
    logradouro: string;
    numero: string;
    complemento: string;
    bairro: string;
    cidade: string;
    uf: string;
    origem: string | null;
    canalPreferido: PreferredChannel;
    descontoPadrao: string;
    observacoes: string;
    consentimentoMarketing: boolean;
}

function estadoInicial(cliente?: ClienteDetalhe | null): FormState {
    return {
        tipo: cliente?.tipo ?? "Individual",
        nome: cliente?.nome ?? "",
        nomeFantasia: cliente?.nomeFantasia ?? "",
        telefone: cliente?.telefone ?? null,
        telefone2: cliente?.telefone2 ?? null,
        temWhatsApp: cliente?.temWhatsApp ?? true,
        documento: cliente?.documento ? maskDocument(cliente.documento) : "",
        email: cliente?.email ?? "",
        nascimento: cliente?.nascimento ?? "",
        cep: cliente?.endereco.cep ?? "",
        logradouro: cliente?.endereco.logradouro ?? "",
        numero: cliente?.endereco.numero ?? "",
        complemento: cliente?.endereco.complemento ?? "",
        bairro: cliente?.endereco.bairro ?? "",
        cidade: cliente?.endereco.cidade ?? "",
        uf: cliente?.endereco.uf ?? "",
        origem: cliente?.origem ?? null,
        canalPreferido: cliente?.canalPreferido ?? "WhatsApp",
        descontoPadrao: cliente?.descontoPadrao != null ? String(cliente.descontoPadrao) : "",
        observacoes: cliente?.observacoes ?? "",
        consentimentoMarketing: cliente?.consentimentos.marketing ?? true,
    };
}

export function CustomerFormSheet({ open, onClose, cliente, onSaved }: CustomerFormSheetProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();
    const edicao = !!cliente;

    const [form, setForm] = useState<FormState>(() => estadoInicial(cliente));
    const [maisDados, setMaisDados] = useState(false);
    const [fields, setFields] = useState<Record<string, string>>({});
    const [erro, setErro] = useState<string | null>(null);
    const [duplicadoId, setDuplicadoId] = useState<string | null>(null);

    // Reabrir a folha com outro cliente tem de recomeçar do zero.
    useEffect(() => {
        if (open) {
            setForm(estadoInicial(cliente));
            setMaisDados(!!cliente);
            setFields({});
            setErro(null);
            setDuplicadoId(null);
        }
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [open, cliente?.id]);

    const set = <K extends keyof FormState>(campo: K, valor: FormState[K]) => setForm((atual) => ({ ...atual, [campo]: valor }));

    async function preencherPorCep(cep: string) {
        if (onlyDigits(cep).length !== 8) return;
        try {
            const endereco = await clientesApi.cep(cep);
            setForm((atual) => ({
                ...atual,
                logradouro: atual.logradouro || (endereco.logradouro ?? ""),
                bairro: atual.bairro || (endereco.bairro ?? ""),
                cidade: endereco.cidade ?? atual.cidade,
                uf: endereco.uf ?? atual.uf,
            }));
        } catch {
            // Conveniência: provedor fora do ar não atrapalha; a pessoa digita o endereço.
        }
    }

    async function preencherPorCnpj(documento: string) {
        if (form.tipo !== "Company" || onlyDigits(documento).length !== 14) return;
        try {
            const cadastro = await clientesApi.cnpj(documento);
            setForm((atual) => ({
                ...atual,
                nome: atual.nome || cadastro.razaoSocial,
                nomeFantasia: atual.nomeFantasia || (cadastro.fantasia ?? ""),
                email: atual.email || (cadastro.email ?? ""),
                cep: atual.cep || (cadastro.endereco.cep ?? ""),
                logradouro: atual.logradouro || (cadastro.endereco.logradouro ?? ""),
                numero: atual.numero || (cadastro.endereco.numero ?? ""),
                bairro: atual.bairro || (cadastro.endereco.bairro ?? ""),
                cidade: atual.cidade || (cadastro.endereco.cidade ?? ""),
                uf: atual.uf || (cadastro.endereco.uf ?? ""),
            }));
            notify.success("Dados do CNPJ preenchidos", cadastro.razaoSocial);
        } catch {
            // Idem: segue sem preenchimento.
        }
    }

    function montarPayload(): ClientePayload {
        return {
            nome: form.nome.trim(),
            telefone: form.telefone ?? "",
            temWhatsApp: form.temWhatsApp,
            tipo: form.tipo,
            nomeFantasia: form.tipo === "Company" ? form.nomeFantasia.trim() || null : null,
            documento: onlyDigits(form.documento) || null,
            telefone2: form.telefone2,
            email: form.email.trim() || null,
            nascimento: form.nascimento || null,
            cep: onlyDigits(form.cep) || null,
            logradouro: form.logradouro.trim() || null,
            numero: form.numero.trim() || null,
            complemento: form.complemento.trim() || null,
            bairro: form.bairro.trim() || null,
            cidade: form.cidade.trim() || null,
            uf: form.uf.trim().toUpperCase() || null,
            origem: form.origem,
            canalPreferido: form.canalPreferido,
            descontoPadrao: form.descontoPadrao ? Number(form.descontoPadrao.replace(",", ".")) : null,
            observacoes: form.observacoes.trim() || null,
            ...(edicao ? {} : { consentimentoMarketing: form.consentimentoMarketing }),
        };
    }

    const salvar = useMutation({
        mutationFn: async () => {
            const payload = montarPayload();
            if (cliente) {
                await clientesApi.atualizar(cliente.id, payload);
                return cliente.id;
            }
            const criado = await clientesApi.criar(payload);
            criado.avisos.forEach((aviso) => notify.warning("Atenção", aviso));
            return criado.id;
        },
        onSuccess: (id) => {
            notify.success(edicao ? "Cliente atualizado" : "Cliente cadastrado", form.nome.trim());
            queryClient.invalidateQueries({ queryKey: ["clientes", tenant?.id ?? null] });
            onSaved?.(id);
            onClose();
        },
        onError: (e) => {
            if (e instanceof ApiError) {
                setFields(e.fields ?? {});
                if (e.code === "documento_duplicado") setDuplicadoId((e.data?.clienteId as string) ?? null);
            }
            setErro(errorMessage(e, "Não deu para salvar o cliente."));
        },
    });

    // Chamado pelo Enter no formulário e pelo botão do rodapé (que vive fora do <form>, na folha).
    function enviar(event?: FormEvent) {
        event?.preventDefault();
        const locais: Record<string, string> = {};
        if (form.nome.trim().length < 2) locais.nome = "Informe o nome do cliente.";
        if (!form.telefone) locais.telefone = "Informe um telefone válido com DDD.";
        setFields(locais);
        setErro(null);
        if (Object.keys(locais).length === 0) salvar.mutate();
    }

    const documentoLabel = form.tipo === "Company" ? "CNPJ" : "CPF";

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            title={edicao ? "Editar cliente" : "Novo cliente"}
            description={edicao ? undefined : "Nome e telefone já bastam — o resto pode vir depois."}
            size="tall"
            isDismissable={!salvar.isPending}
            desktopWidthClassName="sm:max-w-[560px]"
            footer={
                <div className="flex flex-col gap-2 sm:flex-row sm:justify-end">
                    <Button color="secondary" size="lg" className="min-h-11" onClick={onClose} isDisabled={salvar.isPending}>
                        Cancelar
                    </Button>
                    <Button size="lg" className="min-h-11" onClick={() => enviar()} isLoading={salvar.isPending} showTextWhileLoading>
                        {edicao ? "Salvar" : "Cadastrar cliente"}
                    </Button>
                </div>
            }
        >
            <form onSubmit={enviar} noValidate className="flex flex-col gap-5 pb-4">
                <Select
                    label="Tipo de cliente"
                    options={CUSTOMER_TYPE_ITEMS}
                    value={form.tipo}
                    onChange={(valor) => set("tipo", valor as CustomerType)}
                />

                <Input
                    label={form.tipo === "Company" ? "Razão social" : "Nome"}
                    size="md"
                    placeholder={form.tipo === "Company" ? "Como está no CNPJ" : "Nome do cliente"}
                    value={form.nome}
                    onChange={(v) => set("nome", v)}
                    isRequired
                    isInvalid={!!fields.nome}
                    hint={fields.nome}
                    autoFocus={!edicao}
                />

                {form.tipo === "Company" && (
                    <Input
                        label="Nome fantasia"
                        size="md"
                        placeholder="Como a empresa é conhecida"
                        value={form.nomeFantasia}
                        onChange={(v) => set("nomeFantasia", v)}
                    />
                )}

                <PhoneInput
                    value={form.telefone}
                    onChange={(e164) => set("telefone", e164)}
                    isRequired
                    error={fields.telefone}
                    hasWhatsApp={form.temWhatsApp}
                    onWhatsAppChange={(v) => set("temWhatsApp", v)}
                />

                {!edicao && (
                    <Toggle
                        size="sm"
                        switchFirst
                        label="Pode receber lembretes de manutenção"
                        hint="Avisos do próprio serviço são enviados de qualquer forma."
                        isSelected={form.consentimentoMarketing}
                        onChange={(v) => set("consentimentoMarketing", v)}
                    />
                )}

                <button
                    type="button"
                    onClick={() => setMaisDados((v) => !v)}
                    className="flex min-h-11 items-center gap-1.5 self-start text-sm font-semibold text-brand-secondary"
                    aria-expanded={maisDados}
                >
                    {maisDados ? "Menos dados" : "Mais dados (documento, endereço, observações)"}
                    <ChevronDown className={maisDados ? "size-4 rotate-180" : "size-4"} />
                </button>

                {maisDados && (
                    <div className="flex flex-col gap-5 border-t border-secondary pt-5">
                        <Input
                            label={documentoLabel}
                            size="md"
                            inputMode="numeric"
                            placeholder={form.tipo === "Company" ? "00.000.000/0000-00" : "000.000.000-00"}
                            value={form.documento}
                            onChange={(v) => set("documento", maskDocument(v, form.tipo === "Company" ? "cnpj" : "cpf"))}
                            onBlur={() => preencherPorCnpj(form.documento)}
                            isInvalid={!!fields.documento}
                            hint={fields.documento ?? (form.tipo === "Company" ? "Preenchemos os dados pelo CNPJ." : undefined)}
                        />

                        {duplicadoId && (
                            <Button color="link-color" size="md" href={`/clientes/${duplicadoId}`} className="self-start">
                                Abrir o cliente que já tem este documento
                            </Button>
                        )}

                        <Input
                            label="E-mail"
                            type="email"
                            size="md"
                            inputMode="email"
                            placeholder="cliente@email.com"
                            value={form.email}
                            onChange={(v) => set("email", v)}
                            isInvalid={!!fields.email}
                            hint={fields.email}
                        />

                        {form.tipo === "Individual" && (
                            <Input
                                label="Data de nascimento"
                                type="date"
                                size="md"
                                value={form.nascimento}
                                onChange={(v) => set("nascimento", v)}
                                hint="Usada só para a mensagem de aniversário, se estiver ligada."
                            />
                        )}

                        <PhoneInput label="Segundo telefone" value={form.telefone2} onChange={(e164) => set("telefone2", e164)} validateOnBlur />

                        <div className="grid grid-cols-2 gap-4">
                            <Input
                                label="CEP"
                                size="md"
                                inputMode="numeric"
                                placeholder="60000-000"
                                value={form.cep}
                                onChange={(v) => set("cep", v)}
                                onBlur={() => preencherPorCep(form.cep)}
                            />
                            <Input label="Número" size="md" value={form.numero} onChange={(v) => set("numero", v)} />
                            <Input label="Logradouro" size="md" className="col-span-2" value={form.logradouro} onChange={(v) => set("logradouro", v)} />
                            <Input label="Bairro" size="md" value={form.bairro} onChange={(v) => set("bairro", v)} />
                            <Input label="Complemento" size="md" value={form.complemento} onChange={(v) => set("complemento", v)} />
                            <Input label="Cidade" size="md" value={form.cidade} onChange={(v) => set("cidade", v)} />
                            <Input
                                label="UF"
                                size="md"
                                maxLength={2}
                                value={form.uf}
                                onChange={(v) => set("uf", v.toUpperCase())}
                                isInvalid={!!fields.uf}
                                hint={fields.uf}
                            />
                        </div>

                        <Select
                            label="Como chegou à oficina"
                            options={CUSTOMER_SOURCE_ITEMS}
                            value={form.origem}
                            onChange={(v) => set("origem", v)}
                            placeholder="Selecione a origem"
                        />

                        <Select
                            label="Canal preferido"
                            options={PREFERRED_CHANNEL_ITEMS}
                            value={form.canalPreferido}
                            onChange={(v) => set("canalPreferido", v as PreferredChannel)}
                        />

                        <Input
                            label="Desconto contratual (%)"
                            size="md"
                            inputMode="decimal"
                            placeholder="0"
                            value={form.descontoPadrao}
                            onChange={(v) => set("descontoPadrao", v.replace(/[^\d,.]/g, ""))}
                            isInvalid={!!fields.descontoPadrao}
                            hint={fields.descontoPadrao ?? "Sugerido como desconto nos orçamentos deste cliente."}
                        />

                        <Input
                            label="Observações"
                            size="md"
                            placeholder="O que a equipe precisa saber sobre este cliente"
                            value={form.observacoes}
                            onChange={(v) => set("observacoes", v)}
                        />
                    </div>
                )}

                {erro && (
                    <p role="alert" className="text-sm text-error-primary">
                        {erro}
                    </p>
                )}
            </form>
        </BottomSheet>
    );
}
