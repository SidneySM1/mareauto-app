// Aba Oficina (TELAS §3.29; CFG-01): nome, fantasia, CNPJ, telefone, e-mail, endereço, fuso e logo.
// É o cadastro que aparece no WhatsApp do cliente e no topo das páginas públicas /p/*, então o
// nome e o logo têm peso maior do que "mais um formulário".
import { type ChangeEvent, useEffect, useRef, useState } from "react";
import { Trash01, UploadCloud02 } from "@untitledui/icons";
import { useMutation } from "@tanstack/react-query";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { PhoneInput } from "@/components/shared/phone-input";
import { errorMessage } from "@/lib/api";
import { type ConfiguracoesCompletas, type OficinaBody, configuracoesApi } from "@/lib/api/configuracoes";
import { CFG_FUSOS } from "@/lib/labels/configuracoes";
import { notify } from "@/lib/notify";
import { formatCnpj, maskDocument } from "@/utils/document";
import { Avisos, BarraDeSalvar, Campos, Secao } from "./secao";

export interface OficinaFormProps {
    dados: ConfiguracoesCompletas;
    podeEditar: boolean;
    salvando: boolean;
    avisos: readonly string[];
    onSalvar: (body: OficinaBody) => void;
}

/** Estado local do formulário — texto cru, do jeito que a pessoa digita. */
interface Rascunho {
    nome: string;
    nomeFantasia: string;
    cnpj: string;
    telefone: string;
    email: string;
    timezone: string;
    logoUrl: string;
    logradouro: string;
    numero: string;
    complemento: string;
    bairro: string;
    cidade: string;
    uf: string;
    cep: string;
}

function doDados(d: ConfiguracoesCompletas): Rascunho {
    const e = d.oficina.endereco ?? {};
    return {
        nome: d.oficina.nome ?? "",
        nomeFantasia: d.oficina.nomeFantasia ?? "",
        cnpj: d.oficina.cnpj ? formatCnpj(d.oficina.cnpj) : "",
        telefone: d.oficina.telefone ?? "",
        email: d.oficina.email ?? "",
        timezone: d.oficina.timezone ?? "America/Sao_Paulo",
        logoUrl: d.oficina.logoUrl ?? "",
        logradouro: e.logradouro ?? "",
        numero: e.numero ?? "",
        complemento: e.complemento ?? "",
        bairro: e.bairro ?? "",
        cidade: e.cidade ?? "",
        uf: e.uf ?? "",
        cep: e.cep ?? "",
    };
}

/** 2 MB: o logo entra em mensagem e em impressão; arquivo maior que isso é sempre desperdício. */
const MAX_LOGO_MB = 2;

export function OficinaForm({ dados, podeEditar, salvando, avisos, onSalvar }: OficinaFormProps) {
    const [form, setForm] = useState<Rascunho>(() => doDados(dados));
    const original = useRef(form);
    const arquivoRef = useRef<HTMLInputElement>(null);

    // A resposta do PUT devolve o estado novo inteiro: o formulário reinicia a partir dele, e o
    // "sujo" volta a false sem a tela precisar adivinhar o que o servidor normalizou (CNPJ, telefone).
    useEffect(() => {
        const novo = doDados(dados);
        setForm(novo);
        original.current = novo;
    }, [dados]);

    const set = <K extends keyof Rascunho>(campo: K, valor: Rascunho[K]) => setForm((f) => ({ ...f, [campo]: valor }));

    const sujo = (Object.keys(form) as (keyof Rascunho)[]).some((k) => form[k] !== original.current[k]);

    const enviarLogo = useMutation({
        mutationFn: (arquivo: File) => configuracoesApi.enviarLogo(arquivo),
        onSuccess: (r) => {
            set("logoUrl", r.url);
            notify.success("Logo enviado", "Salve a aba para a oficina passar a usá-lo.");
        },
        onError: (erro) => notify.warning("Não deu para enviar o logo", errorMessage(erro)),
    });

    const escolherArquivo = (evento: ChangeEvent<HTMLInputElement>) => {
        const arquivo = evento.target.files?.[0];
        evento.target.value = "";
        if (!arquivo) return;
        if (!arquivo.type.startsWith("image/")) {
            notify.warning("Arquivo não aceito", "Envie uma imagem PNG, JPG, WEBP ou SVG.");
            return;
        }
        if (arquivo.size > MAX_LOGO_MB * 1024 * 1024) {
            notify.warning("Imagem grande demais", `O logo precisa ter até ${MAX_LOGO_MB} MB.`);
            return;
        }
        enviarLogo.mutate(arquivo);
    };

    const salvar = () =>
        onSalvar({
            nome: form.nome.trim(),
            nomeFantasia: form.nomeFantasia.trim(),
            cnpj: form.cnpj.replace(/\D/g, ""),
            telefone: form.telefone.trim(),
            email: form.email.trim(),
            timezone: form.timezone,
            logoUrl: form.logoUrl.trim(),
            logradouro: form.logradouro.trim(),
            numero: form.numero.trim(),
            complemento: form.complemento.trim(),
            bairro: form.bairro.trim(),
            cidade: form.cidade.trim(),
            uf: form.uf.trim().toUpperCase(),
            cep: form.cep.replace(/\D/g, ""),
        });

    return (
        <div className="flex flex-col gap-4">
            <Secao titulo="Identificação" descricao="É este nome que o cliente vê no WhatsApp e no link de acompanhamento.">
                <Campos>
                    <Input
                        label="Nome da oficina"
                        isRequired
                        value={form.nome}
                        onChange={(v) => set("nome", v)}
                        isDisabled={!podeEditar}
                        placeholder="Maré Auto Centro Automotivo"
                    />
                    <Input
                        label="Nome fantasia"
                        value={form.nomeFantasia}
                        onChange={(v) => set("nomeFantasia", v)}
                        isDisabled={!podeEditar}
                        hint="Usado nas mensagens quando preenchido."
                        placeholder="Maré Auto"
                    />
                    <Input
                        label="CNPJ"
                        value={form.cnpj}
                        onChange={(v) => set("cnpj", maskDocument(v, "cnpj"))}
                        isDisabled={!podeEditar}
                        inputMode="numeric"
                        placeholder="00.000.000/0000-00"
                    />
                    <PhoneInput
                        label="WhatsApp da oficina"
                        value={form.telefone}
                        // O PhoneInput devolve E.164 quando o número fecha e `null` enquanto está
                        // incompleto: guardamos o texto cru nesse caso, para não apagar o que a
                        // pessoa está digitando no meio do número.
                        onChange={(e164, cru) => set("telefone", e164 ?? cru)}
                        isDisabled={!podeEditar}
                        hint="Vira o botão “Falar com a oficina” nas páginas do cliente."
                    />
                    <Input
                        label="E-mail"
                        type="email"
                        value={form.email}
                        onChange={(v) => set("email", v)}
                        isDisabled={!podeEditar}
                        placeholder="contato@oficina.com.br"
                    />
                    <Select
                        label="Fuso horário"
                        options={CFG_FUSOS}
                        value={form.timezone}
                        onChange={(v) => set("timezone", v)}
                        isDisabled={!podeEditar}
                        hint="Define “hoje”, as janelas de mensagem e a hora dos lotes."
                    />
                </Campos>
            </Secao>

            <Secao titulo="Logo" descricao="Aparece no topo das páginas do cliente, na impressão da OS e no menu.">
                <div className="flex flex-col items-start gap-4 sm:flex-row sm:items-center">
                    <div className="flex size-20 shrink-0 items-center justify-center overflow-hidden rounded-xl bg-secondary ring-1 ring-secondary">
                        {form.logoUrl ? (
                            <img src={form.logoUrl} alt="Logo da oficina" className="size-full object-contain" />
                        ) : (
                            <span className="px-2 text-center text-xs text-quaternary">Sem logo</span>
                        )}
                    </div>
                    <div className="flex min-w-0 flex-col gap-2">
                        <div className="flex flex-wrap gap-2">
                            <Button
                                size="md"
                                color="secondary"
                                className="min-h-11"
                                iconLeading={UploadCloud02}
                                isDisabled={!podeEditar}
                                isLoading={enviarLogo.isPending}
                                onClick={() => arquivoRef.current?.click()}
                            >
                                {form.logoUrl ? "Trocar imagem" : "Enviar imagem"}
                            </Button>
                            {form.logoUrl && (
                                <Button
                                    size="md"
                                    color="link-gray"
                                    className="min-h-11"
                                    iconLeading={Trash01}
                                    isDisabled={!podeEditar}
                                    onClick={() => set("logoUrl", "")}
                                >
                                    Remover
                                </Button>
                            )}
                        </div>
                        <p className="text-xs text-tertiary">PNG, JPG, WEBP ou SVG de até {MAX_LOGO_MB} MB. Fundo transparente fica melhor.</p>
                        {/* Campo de endereço ao lado do upload: a oficina que já hospeda o logo em
                            outro lugar cola o link aqui, e é o caminho que funciona hoje nas páginas
                            públicas (o arquivo enviado exige token de acesso — ver notas). */}
                        <Input
                            label="Ou cole o endereço de uma imagem"
                            value={form.logoUrl}
                            onChange={(v) => set("logoUrl", v)}
                            isDisabled={!podeEditar}
                            placeholder="https://..."
                            hint="Vale para a impressão da OS e para as páginas que o cliente abre."
                        />
                        {/* Input nativo escondido: o visual é o botão acima, o alvo de toque é dele. */}
                        <input
                            ref={arquivoRef}
                            type="file"
                            accept="image/png,image/jpeg,image/webp,image/svg+xml"
                            className="hidden"
                            onChange={escolherArquivo}
                            aria-hidden="true"
                            tabIndex={-1}
                        />
                    </div>
                </div>
            </Secao>

            <Secao titulo="Endereço" descricao="Entra na impressão da OS e ajuda o cliente a achar a oficina.">
                <Campos>
                    <Input
                        label="CEP"
                        value={form.cep}
                        onChange={(v) => set("cep", v.replace(/\D/g, "").slice(0, 8))}
                        isDisabled={!podeEditar}
                        inputMode="numeric"
                        placeholder="60000000"
                    />
                    <Input label="Logradouro" value={form.logradouro} onChange={(v) => set("logradouro", v)} isDisabled={!podeEditar} />
                    <Input label="Número" value={form.numero} onChange={(v) => set("numero", v)} isDisabled={!podeEditar} />
                    <Input label="Complemento" value={form.complemento} onChange={(v) => set("complemento", v)} isDisabled={!podeEditar} />
                    <Input label="Bairro" value={form.bairro} onChange={(v) => set("bairro", v)} isDisabled={!podeEditar} />
                    <Input label="Cidade" value={form.cidade} onChange={(v) => set("cidade", v)} isDisabled={!podeEditar} />
                    <Input
                        label="UF"
                        value={form.uf}
                        onChange={(v) => set("uf", v.replace(/[^A-Za-z]/g, "").slice(0, 2).toUpperCase())}
                        isDisabled={!podeEditar}
                        placeholder="CE"
                    />
                </Campos>
                <BarraDeSalvar
                    sujo={sujo}
                    salvando={salvando}
                    podeEditar={podeEditar}
                    onSalvar={salvar}
                    onDescartar={() => setForm(original.current)}
                    aviso={<Avisos itens={avisos} />}
                />
            </Secao>
        </div>
    );
}

export default OficinaForm;
