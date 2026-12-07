// CustomerLookup (contrato de TELAS §4; usado pelo wizard de Nova entrada do módulo `os` e pela
// Agenda): digita-se o telefone e, com 10/11 dígitos válidos, ele consulta
// GET /api/clientes/por-telefone. Achou → mostra o cliente e devolve pelo onSelect; não achou →
// oferece criar com nome + telefone, que é o mínimo do cadastro (RN-01).
//
// Quem usa fica com UMA responsabilidade: reagir ao onSelect. O componente não navega e não
// depende de rota, justamente para caber dentro de um passo de wizard.
import { useEffect, useState } from "react";
import { useMutation, useQuery } from "@tanstack/react-query";
import { CheckCircle, SearchLg, UserPlus01 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { PhoneInput } from "@/components/shared/phone-input";
import { errorMessage } from "@/lib/api";
import { type ClientePorTelefone, clientesApi, clientesKeys } from "@/lib/api/clientes";
import { useAuth } from "@/lib/auth";
import { notify } from "@/lib/notify";
import { isValidPhone } from "@/utils/phone";
import { cx } from "@/utils/cx";

/** O que o lookup entrega: um cliente existente ou um recém-criado (mesmo formato). */
export interface ClienteSelecionado {
    id: string;
    nome: string;
    telefone: string | null;
    temWhatsApp: boolean;
    /** true quando o cliente acabou de ser criado por aqui. */
    novo: boolean;
}

export interface CustomerLookupProps {
    onSelect: (cliente: ClienteSelecionado) => void;
    /** Telefone inicial (ex.: veio do WhatsApp do Radar). */
    telefoneInicial?: string | null;
    /** Permite cadastrar quando não encontra (padrão true). */
    allowCreate?: boolean;
    autoFocus?: boolean;
    label?: string;
    className?: string;
}

export function CustomerLookup({
    onSelect,
    telefoneInicial,
    allowCreate = true,
    autoFocus,
    label = "Telefone do cliente",
    className,
}: CustomerLookupProps) {
    const { tenant } = useAuth();
    const [telefone, setTelefone] = useState<string | null>(telefoneInicial ?? null);
    const [nome, setNome] = useState("");
    const [temWhatsApp, setTemWhatsApp] = useState(true);
    const [criando, setCriando] = useState(false);

    // Só consulta com telefone válido: evita uma chamada por tecla digitada.
    const habilitado = !!telefone && isValidPhone(telefone);

    const consulta = useQuery({
        queryKey: clientesKeys.porTelefone(tenant?.id, telefone ?? ""),
        queryFn: () => clientesApi.porTelefone(telefone!),
        enabled: habilitado,
        staleTime: 15_000,
    });

    const encontrado = (consulta.data ?? null) as ClientePorTelefone | null;
    const naoEncontrado = habilitado && !consulta.isFetching && consulta.isSuccess && !encontrado;

    // Cliente achado entra direto: no balcão a pessoa digita o número e segue.
    useEffect(() => {
        if (encontrado) {
            onSelect({
                id: encontrado.id,
                nome: encontrado.nome,
                telefone: encontrado.telefone ?? encontrado.telefoneMascarado,
                temWhatsApp: encontrado.temWhatsApp,
                novo: false,
            });
            setCriando(false);
        }
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [encontrado?.id]);

    const criar = useMutation({
        mutationFn: () => clientesApi.criar({ nome: nome.trim(), telefone: telefone!, temWhatsApp }),
        onSuccess: (cliente) => {
            cliente.avisos.forEach((aviso) => notify.warning("Atenção", aviso));
            notify.success("Cliente cadastrado", cliente.nome);
            onSelect({ id: cliente.id, nome: cliente.nome, telefone: cliente.telefone, temWhatsApp: cliente.temWhatsApp, novo: true });
        },
        onError: (erro) => notify.error("Não deu para cadastrar", errorMessage(erro)),
    });

    return (
        <div className={cx("flex flex-col gap-4", className)}>
            <PhoneInput
                label={label}
                value={telefone}
                onChange={(e164) => {
                    setTelefone(e164);
                    setCriando(false);
                }}
                hasWhatsApp={temWhatsApp}
                onWhatsAppChange={criando ? setTemWhatsApp : undefined}
                autoFocus={autoFocus}
                hint={!habilitado ? "Digite o número com DDD para buscar." : undefined}
            />

            {habilitado && consulta.isFetching && (
                <p className="flex items-center gap-2 text-sm text-tertiary">
                    <SearchLg className="size-4 animate-pulse" />
                    Procurando cliente…
                </p>
            )}

            {encontrado && (
                <div className="flex items-start gap-3 rounded-xl bg-success-primary p-3 ring-1 ring-success_subtle ring-inset">
                    <CheckCircle className="mt-0.5 size-4.5 shrink-0 text-fg-success-primary" />
                    <div className="flex min-w-0 flex-col">
                        <span className="truncate font-semibold text-primary">{encontrado.nome}</span>
                        <span className="text-sm text-tertiary tabular-nums">{encontrado.telefone ?? encontrado.telefoneMascarado}</span>

                        {/* Os carros do cliente. Não é enfeite: nome igual é comum ("José Silva") e a
                            placa é o que confirma, num olhar, que a recepção achou a pessoa certa. O
                            backend devolvia `[]` com um comentário dizendo que faltava ligar, e a tela
                            nem lia o campo — então ninguém nunca viu esta linha. */}
                        {encontrado.veiculos.length > 0 && (
                            <span className="truncate text-xs text-tertiary">
                                {encontrado.veiculos
                                    .slice(0, 3)
                                    .map((v) => [v.familia || v.modelo, v.placaFormatada].filter(Boolean).join(" "))
                                    .join(" · ")}
                                {encontrado.veiculos.length > 3 && ` · +${encontrado.veiculos.length - 3}`}
                            </span>
                        )}

                        {!encontrado.ativo && <span className="text-xs text-warning-primary">Cliente inativo — será reativado ao dar entrada.</span>}
                    </div>
                </div>
            )}

            {naoEncontrado && allowCreate && !criando && (
                <div className="flex flex-col gap-2 rounded-xl bg-secondary p-3">
                    <p className="text-sm text-secondary">Nenhum cliente com este telefone.</p>
                    <Button color="secondary" size="md" iconLeading={UserPlus01} className="min-h-11" onClick={() => setCriando(true)}>
                        Cadastrar com nome e telefone
                    </Button>
                </div>
            )}

            {criando && (
                <div className="flex flex-col gap-3 rounded-xl bg-secondary p-3">
                    <Input
                        label="Nome do cliente"
                        size="md"
                        placeholder="Como está no documento ou como ele se apresenta"
                        value={nome}
                        onChange={setNome}
                        isRequired
                        autoFocus
                    />
                    <Button
                        size="md"
                        className="min-h-11"
                        onClick={() => criar.mutate()}
                        isLoading={criar.isPending}
                        showTextWhileLoading
                        isDisabled={nome.trim().length < 2}
                    >
                        Cadastrar e continuar
                    </Button>
                </div>
            )}

            {consulta.isError && (
                <p role="alert" className="text-sm text-error-primary">
                    {errorMessage(consulta.error, "Não deu para buscar o cliente agora.")}
                </p>
            )}
        </div>
    );
}
